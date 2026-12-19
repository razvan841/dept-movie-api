using MovieApi.Recommendations;

namespace MovieApi.Movies;

public record Filmography(string Person, IReadOnlyList<TmdbMovie> Movies)
{
    public bool Includes(TmdbMovie movie) => Movies.Any(other => other.Id == movie.Id);
}

public class MovieSearch(TmdbClient tmdb, Recommender recommender)
{
    private const int NamesakesToCompare = 5;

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

    // Several people can have the same name. This picks the one whose movies in this role have the most votes,
    // so "Steve McQueen" finds the actor when looking for an actor, and the director when looking for a director.
    public async Task<Filmography?> FindPersonAsync(
        string? name, bool asDirector, bool includeAdult, CancellationToken cancellation)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        name = name.Trim();
        var people = await tmdb.FindPeopleAsync(name, includeAdult, cancellation);
        var candidates = await Task.WhenAll(people.Take(NamesakesToCompare).Select(async person =>
        {
            var credits = await tmdb.GetPersonCreditsAsync(person.Id, cancellation);
            var movies = asDirector ? credits.Crew.Where(movie => movie.Job == "Director") : credits.Cast;
            return new Filmography(person.Name, [.. movies.DistinctBy(movie => movie.Id)]);
        }));

        return candidates
            .Where(candidate => candidate.Movies.Count > 0)
            // A full name wins from a more famous person with a similar one: Michael Jordan and Michael B. Jordan.
            .OrderByDescending(candidate => name.Contains(' ') && candidate.Person.Equals(name, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(candidate => candidate.Movies.Sum(movie => movie.VoteCount))
            .FirstOrDefault();
    }
}
