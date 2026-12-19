using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Hybrid;
using Polly.Timeout;

namespace MovieApi.Movies;

// Total is null when there can be more matches, but nobody knows how many.
public record TmdbMatches(IReadOnlyList<TmdbMovie> Movies, int? Total);

public record TmdbPage<T>(T[] Results, int TotalPages, int TotalResults);

// Job is only filled in for the crew part of a person's credits.
public record TmdbMovie(
    int Id, string Title, string? Overview, string? ReleaseDate, string? PosterPath,
    int[] GenreIds, double VoteAverage, int VoteCount, bool Adult, string? Job);

public record TmdbPerson(int Id, string Name);

public record TmdbPersonCredits(TmdbMovie[] Cast, TmdbMovie[] Crew);

public record TmdbPersonDetails(int Id, string Name, TmdbPersonCredits MovieCredits);

public record TmdbDetails(
    int Id, string Title, string? Tagline, string? Overview, string? ReleaseDate, int? Runtime, string? PosterPath,
    Genre[] Genres, double VoteAverage, int VoteCount, TmdbMovieCredits Credits);

public record TmdbMovieCredits(TmdbCredit[] Cast, TmdbCredit[] Crew);

public record TmdbCredit(int Id, string Name, string? Job);

public class TmdbClient(HttpClient http, HybridCache cache)
{
    // TMDB allows about 40 requests per second.
    private const int ParallelRequests = 10;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public Task<TmdbMatches> SearchAsync(
        string title, int? year, bool includeAdult, int limit, Func<TmdbMovie, bool>? filter, CancellationToken cancellation) =>
        GetMoviesAsync("search/movie", new()
        {
            ["query"] = title,
            ["primary_release_year"] = Text(year),
            ["include_adult"] = Text(includeAdult)
        }, limit, filter, cancellation);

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
        }, request.Limit, filter: null, cancellation);

    public async Task<TmdbPerson[]> FindPeopleAsync(string name, bool includeAdult, CancellationToken cancellation) =>
        (await GetAsync<TmdbPage<TmdbPerson>>("search/person", new()
        {
            ["query"] = name,
            ["include_adult"] = Text(includeAdult)
        }, cancellation))!.Results;

    // Returns null when the person does not exist.
    public Task<TmdbPersonDetails?> GetPersonAsync(int id, CancellationToken cancellation) =>
        GetAsync<TmdbPersonDetails>($"person/{id}", new() { ["append_to_response"] = "movie_credits" }, cancellation);

    // Returns null when the movie does not exist.
    public Task<TmdbDetails?> GetDetailsAsync(int id, CancellationToken cancellation) =>
        GetAsync<TmdbDetails>($"movie/{id}", new() { ["append_to_response"] = "credits" }, cancellation);

    // Leaves out movies that do not exist.
    public async Task<IReadOnlyCollection<TmdbDetails>> GetDetailsAsync(IEnumerable<int> ids, CancellationToken cancellation)
    {
        var movies = new ConcurrentBag<TmdbDetails>();
        var options = new ParallelOptions { MaxDegreeOfParallelism = ParallelRequests, CancellationToken = cancellation };
        await Parallel.ForEachAsync(ids, options, async (id, token) =>
        {
            if (await GetDetailsAsync(id, token) is { } movie)
                movies.Add(movie);
        });
        return movies;
    }

    // Loads pages until enough movies pass the filter, or until there are no more pages.
    private async Task<TmdbMatches> GetMoviesAsync(
        string path, Dictionary<string, string?> parameters, int limit, Func<TmdbMovie, bool>? filter, CancellationToken cancellation)
    {
        var first = await GetPage(1);
        var movies = first.Results.Where(Passes).ToList();
        var loadedPages = 1;

        while (movies.Count < limit && loadedPages < first.TotalPages)
        {
            // Not every page adds 20 movies: some do not pass the filter, and TMDB repeats some on a later page.
            // So the pages loaded so far tell how many more it probably takes. Without any movies yet, that is infinite.
            var moviesPerPage = (double)movies.Count / loadedPages;
            var missingPages = Math.Ceiling((limit - movies.Count) / moviesPerPage);
            var availablePages = Math.Min(first.TotalPages - loadedPages, ParallelRequests);
            var batch = Enumerable.Range(loadedPages + 1, (int)Math.Min(missingPages, availablePages)).ToList();
            var pages = await Task.WhenAll(batch.Select(GetPage));
            movies = [.. movies.Concat(pages.SelectMany(page => page.Results).Where(Passes)).DistinctBy(movie => movie.Id)];
            loadedPages += batch.Count;
        }

        var total = filter is null ? first.TotalResults : loadedPages < first.TotalPages ? (int?)null : movies.Count;
        return new TmdbMatches([.. movies.Take(limit)], total);

        bool Passes(TmdbMovie movie) => filter is null || filter(movie);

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
