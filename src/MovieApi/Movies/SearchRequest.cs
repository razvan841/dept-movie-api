using System.ComponentModel.DataAnnotations;

namespace MovieApi.Movies;

public record SearchRequest(
    [StringLength(100)] string? Title,
    [StringLength(100)] string? Actor,
    [StringLength(100)] string? Director,
    [Range(SearchRequest.FirstYear, SearchRequest.LastYear)] int? YearFrom,
    [Range(SearchRequest.FirstYear, SearchRequest.LastYear)] int? YearTo,
    int[]? Genre,
    [Range(0.0, 10.0)] double? MinRating,
    [Range(0, int.MaxValue)] int? MinVotes,
    [AllowedValues(null, "rating", "votes", "newest", "oldest", ErrorMessage = "Sort must be rating, votes, newest or oldest.")] string? Sort,
    bool IncludeAdult = false,
    [Range(1, SearchRequest.MaxLimit)] int Limit = 100,
    [Range(1, SearchRequest.MaxLimit / SearchRequest.PageSize)] int Page = 1)
{
    public const int FirstYear = 1874;
    public const int LastYear = 2030;
    public const int MaxLimit = 500;
    public const int PageSize = 20;

    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Title) && string.IsNullOrWhiteSpace(Actor) && string.IsNullOrWhiteSpace(Director)
        && YearFrom is null && !HasDiscoverFilters;

    // TMDB's title search can filter on a single year, but not on any of these.
    public bool HasDiscoverFilters =>
        Genre is { Length: > 0 } || MinRating is not null || MinVotes is not null || YearFrom != YearTo;

    public bool Accepts(TmdbMovie movie)
    {
        var year = TmdbFormat.Date(movie.ReleaseDate)?.Year;
        return (YearFrom is null || year >= YearFrom)
            && (YearTo is null || year <= YearTo)
            && (Genre is null || Genre.All(genre => movie.GenreIds.Contains(genre)))
            && (MinRating is null || movie.VoteAverage >= MinRating)
            && (MinVotes is null || movie.VoteCount >= MinVotes)
            && (IncludeAdult || !movie.Adult);
    }
}
