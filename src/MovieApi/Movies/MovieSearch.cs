using MovieApi.Recommendations;

namespace MovieApi.Movies;

public record Filmography(int Id, string Person, IReadOnlyList<TmdbMovie> Movies)
{
    public bool Includes(TmdbMovie movie) => Movies.Any(other => other.Id == movie.Id);
}

public class MovieSearch(TmdbClient tmdb, Recommender recommender)
{
    public async Task<TmdbMatches> FindMoviesAsync(
        SearchRequest request, Filmography? actor, Filmography? director, Guid userId, CancellationToken cancellation)
    {
        var matches = await LoadMoviesAsync(request, actor, director, cancellation);
        var movies = matches.Movies;
        return matches with
        {
            // Movies without a release date come last, whether the newest or the oldest go first.
            Movies = request.Sort switch
            {
                "recommended" => await recommender.SortAsync(userId, movies, cancellation),
                "rating" => [.. movies.OrderByDescending(movie => movie.VoteAverage).ThenByDescending(movie => movie.VoteCount)],
                "votes" => [.. movies.OrderByDescending(movie => movie.VoteCount)],
                "newest" => [.. movies.OrderByDescending(movie => TmdbFormat.Date(movie.ReleaseDate))],
                "oldest" => [.. movies.OrderBy(movie => TmdbFormat.Date(movie.ReleaseDate) ?? DateOnly.MaxValue)],
                _ => movies
            }
        };
    }

    private async Task<TmdbMatches> LoadMoviesAsync(
        SearchRequest request, Filmography? actor, Filmography? director, CancellationToken cancellation)
    {
        if (!string.IsNullOrWhiteSpace(request.Title))
        {
            var year = request.YearFrom == request.YearTo ? request.YearFrom : null;
            return await tmdb.SearchAsync(
                request.Title.Trim(), year, request.IncludeAdult, request.Limit, request.HasOtherFilters ? Matches : null, cancellation);
        }

        // Discover can also search by person, but it cannot tell a director from the rest of the crew.
        // A person's own list of movies is exact, and takes a single request.
        if ((director ?? actor) is { } person)
        {
            var movies = person.Movies.Where(Matches).OrderByDescending(movie => movie.VoteCount).ToList();
            return new TmdbMatches([.. movies.Take(request.Limit)], movies.Count);
        }

        return await tmdb.DiscoverAsync(request, cancellation);

        bool Matches(TmdbMovie movie) =>
            request.Accepts(movie) && actor?.Includes(movie) != false && director?.Includes(movie) != false;
    }

    // Everyone with this name who has movies in this role, with the most likely person first: the one whose movies have the
    // most votes. So "Steve McQueen" is the actor when looking for an actor, and the director when looking for a director.
    public async Task<IReadOnlyList<Filmography>> FindPeopleAsync(
        string? name, int? id, bool asDirector, bool includeAdult, CancellationToken cancellation)
    {
        name = name?.Trim() ?? "";
        int[] ids = id is not null ? [id.Value]
            : name == "" ? []
            : [.. (await tmdb.FindPeopleAsync(name, includeAdult, cancellation)).Select(person => person.Id)];
        var people = await Task.WhenAll(ids.Select(person => tmdb.GetPersonAsync(person, cancellation)));

        return [.. people
            .OfType<TmdbPersonDetails>()
            .Select(person => new Filmography(person.Id, person.Name,
            [
                .. (asDirector ? person.MovieCredits.Crew.Where(movie => movie.Job == "Director") : person.MovieCredits.Cast)
                    .Where(movie => includeAdult || !movie.Adult)
                    .DistinctBy(movie => movie.Id)
            ]))
            .Where(person => person.Movies.Count > 0)
            // A full name wins from a more famous person with a similar one: Michael Jordan and Michael B. Jordan.
            .OrderByDescending(person => name.Contains(' ') && person.Person.Equals(name, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(person => person.Movies.Sum(movie => movie.VoteCount))];
    }
}
