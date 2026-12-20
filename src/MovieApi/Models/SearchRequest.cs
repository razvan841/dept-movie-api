using System.ComponentModel.DataAnnotations;
using System.Globalization;
using MovieApi.Tmdb;

namespace MovieApi.Models;

public record SearchRequest(
    [StringLength(100, ErrorMessage = "Title can be at most {1} characters long.")] string? Title,
    [StringLength(100, ErrorMessage = "Actor can be at most {1} characters long.")] string? Actor,
    [StringLength(100, ErrorMessage = "Director can be at most {1} characters long.")] string? Director,
    // Used instead of the name, because several people can have the same one.
    int? ActorId,
    int? DirectorId,
    [MovieYear(ErrorMessage = "Year from must be between {1} and {2}.")] int? YearFrom,
    [MovieYear(ErrorMessage = "Year to must be between {1} and {2}.")] int? YearTo,
    int[]? Genre,
    [Range(0.0, 10.0, ErrorMessage = "Min. rating must be between {1} and {2}.")] double? MinRating,
    [Range(0, int.MaxValue, ErrorMessage = "Min. reviews cannot be negative.")] int? MinVotes,
    [AllowedValues(null, "recommended", "rating", "votes", "newest", "oldest", ErrorMessage = "Sort must be recommended, rating, votes, newest or oldest.")]
    string? Sort,
    bool AnyGenre = false,
    bool IncludeAdult = false,
    [Range(1, SearchRequest.MaxLimit, ErrorMessage = "You can show between {1} and {2} movies.")] int Limit = 100,
    [Range(1, SearchRequest.MaxLimit / SearchRequest.PageSize, ErrorMessage = "Page must be between {1} and {2}.")] int Page = 1)
{
    public const int MaxLimit = 500;
    public const int PageSize = 20;

    public bool HasActor => ActorId is not null || !string.IsNullOrWhiteSpace(Actor);

    public bool HasDirector => DirectorId is not null || !string.IsNullOrWhiteSpace(Director);

    // TMDB's title search can filter on a single year, but not on any of these.
    public bool HasOtherFilters =>
        HasActor || HasDirector || YearFrom != YearTo
        || Genre is { Length: > 0 } || MinRating is not null || MinVotes is not null;

    public bool Accepts(TmdbMovie movie)
    {
        var year = TmdbFormat.Date(movie.ReleaseDate)?.Year;
        return (YearFrom is null || year >= YearFrom)
            && (YearTo is null || year <= YearTo)
            && (Genre is not { Length: > 0 } || (AnyGenre ? Genre.Any(movie.GenreIds.Contains) : Genre.All(movie.GenreIds.Contains)))
            && (MinRating is null || movie.VoteAverage >= MinRating)
            && (MinVotes is null || movie.VoteCount >= MinVotes)
            && (IncludeAdult || !movie.Adult);
    }
}

public class MovieYearAttribute : ValidationAttribute
{
    private const int FirstYear = 1874;
    private static int LastYear => DateTime.UtcNow.Year;

    public override bool IsValid(object? value) => value is not int year || (year >= FirstYear && year <= LastYear);

    public override string FormatErrorMessage(string name) =>
        string.Format(CultureInfo.InvariantCulture, ErrorMessageString, name, FirstYear, LastYear);
}
