using System.Globalization;

namespace MovieApi.Tmdb;

public static class TmdbFormat
{
    // TMDB sends an empty string when it does not know the date.
    public static DateOnly? Date(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    public static string? PosterUrl(string? path) =>
        string.IsNullOrEmpty(path) ? null : $"https://image.tmdb.org/t/p/w342{path}";
}
