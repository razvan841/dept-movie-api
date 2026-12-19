using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Hybrid;
using Polly.Timeout;

namespace MovieApi.Movies;

public record TmdbMatches(IReadOnlyList<TmdbMovie> Movies, int Total);

public record TmdbPage<T>(T[] Results, int TotalPages, int TotalResults);

// Job is only filled in for the crew part of a person's credits.
public record TmdbMovie(
    int Id, string Title, string? Overview, string? ReleaseDate, string? PosterPath,
    int[] GenreIds, double VoteAverage, int VoteCount, bool Adult, string? Job);

public record TmdbPerson(int Id, string Name);

public record TmdbPersonCredits(TmdbMovie[] Cast, TmdbMovie[] Crew);

public record TmdbDetails(
    int Id, string Title, string? Tagline, string? Overview, string? ReleaseDate, int? Runtime, string? PosterPath,
    Genre[] Genres, double VoteAverage, int VoteCount, TmdbMovieCredits Credits);

public record TmdbMovieCredits(TmdbCredit[] Cast, TmdbCredit[] Crew);

public record TmdbCredit(string Name, string? Job);

public class TmdbClient(HttpClient http, HybridCache cache)
{
    private const int PageSize = 20;
    // TMDB allows about 40 requests per second.
    private const int ParallelRequests = 10;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public Task<TmdbMatches> SearchAsync(
        string title, int? year, bool includeAdult, int limit, CancellationToken cancellation) =>
        GetMoviesAsync("search/movie", new()
        {
            ["query"] = title,
            ["primary_release_year"] = Text(year),
            ["include_adult"] = Text(includeAdult)
        }, limit, cancellation);

    public Task<TmdbMatches> DiscoverAsync(SearchRequest request, CancellationToken cancellation) =>
        GetMoviesAsync("discover/movie", new()
        {
            ["primary_release_date.gte"] = request.YearFrom is { } from ? $"{from}-01-01" : null,
            ["primary_release_date.lte"] = request.YearTo is { } to ? $"{to}-12-31" : null,
            // A comma means "and". TMDB also supports "or", with a pipe.
            ["with_genres"] = request.Genre is { Length: > 0 } genres ? string.Join(',', genres) : null,
            ["vote_average.gte"] = Text(request.MinRating),
            ["vote_count.gte"] = Text(request.MinVotes),
            ["include_adult"] = Text(request.IncludeAdult)
        }, request.Limit, cancellation);

    public async Task<TmdbPerson[]> FindPeopleAsync(string name, bool includeAdult, CancellationToken cancellation) =>
        (await GetAsync<TmdbPage<TmdbPerson>>("search/person", new()
        {
            ["query"] = name,
            ["include_adult"] = Text(includeAdult)
        }, cancellation))!.Results;

    public async Task<TmdbPersonCredits> GetPersonCreditsAsync(int personId, CancellationToken cancellation) =>
        await GetAsync<TmdbPersonCredits>($"person/{personId}/movie_credits", [], cancellation) ?? new([], []);

    // Returns null when the movie does not exist.
    public Task<TmdbDetails?> GetDetailsAsync(int id, CancellationToken cancellation) =>
        GetAsync<TmdbDetails>($"movie/{id}", new() { ["append_to_response"] = "credits" }, cancellation);

    private async Task<TmdbMatches> GetMoviesAsync(
        string path, Dictionary<string, string?> parameters, int limit, CancellationToken cancellation)
    {
        var first = await GetPage(1);
        var movies = first.Results.ToList();
        var loadedPages = 1;

        // TMDB repeats some movies on a later page, so reaching the limit can take a few extra pages.
        while (movies.Count < limit && loadedPages < first.TotalPages)
        {
            var missingPages = Math.Min((limit - movies.Count + PageSize - 1) / PageSize, first.TotalPages - loadedPages);
            var batch = Enumerable.Range(loadedPages + 1, Math.Min(missingPages, ParallelRequests)).ToList();
            var pages = await Task.WhenAll(batch.Select(GetPage));
            movies = [.. movies.Concat(pages.SelectMany(page => page.Results)).DistinctBy(movie => movie.Id)];
            loadedPages += batch.Count;
        }

        return new TmdbMatches([.. movies.Take(limit)], first.TotalResults);

        async Task<TmdbPage<TmdbMovie>> GetPage(int page) =>
            (await GetAsync<TmdbPage<TmdbMovie>>(path, new(parameters) { ["page"] = Text(page) }, cancellation))!;
    }

    // Keeps every answer in the cache, under the address it came from. Failed requests are not kept.
    private async Task<T?> GetAsync<T>(string path, Dictionary<string, string?> parameters, CancellationToken cancellation)
        where T : class
    {
        var url = QueryHelpers.AddQueryString(path, parameters);
        return await cache.GetOrCreateAsync("tmdb:" + url, async token => await FetchAsync<T>(url, token), cancellationToken: cancellation);
    }

    // Returns null when TMDB does not know the movie or person.
    private async Task<T?> FetchAsync<T>(string url, CancellationToken cancellation) where T : class
    {
        try
        {
            using var response = await http.GetAsync(url, cancellation);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return null;

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<T>(Json, cancellation);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or TimeoutRejectedException
            or TaskCanceledException { InnerException: TimeoutException })
        {
            throw new TmdbException(exception);
        }
    }

    private static string? Text(int? value) => value?.ToString(CultureInfo.InvariantCulture);

    private static string? Text(double? value) => value?.ToString(CultureInfo.InvariantCulture);

    private static string Text(bool value) => value ? "true" : "false";
}
