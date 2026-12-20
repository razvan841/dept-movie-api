using MovieApi.Tmdb;

namespace MovieApi.Models;

public record MovieSummary(
    int Id, string Title, DateOnly? ReleaseDate, string? Overview, string[] Genres,
    double Rating, int VoteCount, string? PosterUrl)
{
    public static MovieSummary From(TmdbMovie movie) => new(
        movie.Id, movie.Title, TmdbFormat.Date(movie.ReleaseDate), movie.Overview, Tmdb.Genres.NamesOf(movie.GenreIds),
        movie.VoteAverage, movie.VoteCount, TmdbFormat.PosterUrl(movie.PosterPath));

    public static MovieSummary From(TmdbDetails movie) => new(
        movie.Id, movie.Title, TmdbFormat.Date(movie.ReleaseDate), movie.Overview, [.. movie.Genres.Select(genre => genre.Name)],
        movie.VoteAverage, movie.VoteCount, TmdbFormat.PosterUrl(movie.PosterPath));
}

public record MovieDetails(
    int Id, string Title, string? Tagline, DateOnly? ReleaseDate, string? Overview, string[] Genres, int? RuntimeMinutes,
    double Rating, int VoteCount, TmdbPerson[] Directors, TmdbPerson[] Cast, string? PosterUrl, string[] Interactions)
{
    private const int CastSize = 10;

    public static MovieDetails From(TmdbDetails movie, string? actor, string[] interactions) => new(
        movie.Id, movie.Title, movie.Tagline, TmdbFormat.Date(movie.ReleaseDate), movie.Overview,
        [.. movie.Genres.Select(genre => genre.Name)],
        movie.Runtime is > 0 ? movie.Runtime : null,
        movie.VoteAverage, movie.VoteCount,
        [.. movie.Credits.Crew.Where(person => person.Job == "Director").Select(person => new TmdbPerson(person.Id, person.Name))],
        MainCast(movie.Credits.Cast, actor),
        TmdbFormat.PosterUrl(movie.PosterPath),
        interactions);

    // The given actor is always included, even with a smaller role. Someone with two roles is only listed once.
    private static TmdbPerson[] MainCast(TmdbCredit[] cast, string? actor)
    {
        var people = cast.Select(person => new TmdbPerson(person.Id, person.Name)).Distinct().ToList();
        return
        [
            .. people.Take(CastSize),
            .. people.Skip(CastSize).Where(person => person.Name.Equals(actor, StringComparison.OrdinalIgnoreCase))
        ];
    }
}
