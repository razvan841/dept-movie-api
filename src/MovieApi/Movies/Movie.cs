using System.Globalization;

namespace MovieApi.Movies;

public record MovieSummary(
    int Id, string Title, DateOnly? ReleaseDate, string? Overview, string[] Genres,
    double Rating, int VoteCount, string? PosterUrl)
{
    public static MovieSummary From(TmdbMovie movie) => new(
        movie.Id, movie.Title, TmdbFormat.Date(movie.ReleaseDate), movie.Overview, Movies.Genres.NamesOf(movie.GenreIds),
        movie.VoteAverage, movie.VoteCount, TmdbFormat.PosterUrl(movie.PosterPath));
}

public record MovieDetails(
    int Id, string Title, string? Tagline, DateOnly? ReleaseDate, string? Overview, string[] Genres, int? RuntimeMinutes,
    double Rating, int VoteCount, string[] Directors, string[] Cast, string? PosterUrl)
{
    private const int CastSize = 5;

    public static MovieDetails From(TmdbDetails movie) => new(
        movie.Id, movie.Title, movie.Tagline, TmdbFormat.Date(movie.ReleaseDate), movie.Overview,
        [.. movie.Genres.Select(genre => genre.Name)],
        movie.Runtime is > 0 ? movie.Runtime : null,
        movie.VoteAverage, movie.VoteCount,
        [.. movie.Credits.Crew.Where(person => person.Job == "Director").Select(person => person.Name)],
        [.. movie.Credits.Cast.Take(CastSize).Select(person => person.Name)],
        TmdbFormat.PosterUrl(movie.PosterPath));
}

public static class TmdbFormat
{
    // TMDB sends an empty string when it does not know the date.
    public static DateOnly? Date(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    public static string? PosterUrl(string? path) =>
        string.IsNullOrEmpty(path) ? null : $"https://image.tmdb.org/t/p/w342{path}";
}
