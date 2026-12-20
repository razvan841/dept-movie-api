using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using MovieApi.Models;
using Polly.Timeout;

namespace MovieApi.Tests;

// Redis is unreachable in all tests, so they also show that the app works without it.
[Collection("api")]
public class ReliabilityTests
{
    private readonly ApiFixture _fixture;
    private readonly FakeTmdb _tmdb;
    private readonly HttpClient _client;

    public ReliabilityTests(ApiFixture fixture)
    {
        _fixture = fixture;
        fixture.Api.ResetTmdb();
        _tmdb = fixture.Api.Tmdb;
        _client = fixture.Api.CreateLoggedInClient();
    }

    [Fact]
    public async Task Repeating_sorting_and_paging_a_search_needs_no_new_tmdb_requests()
    {
        _tmdb.RespondWithMovies(Movies(60));
        await Get("title=x&limit=60");
        Assert.Equal(3, _tmdb.Requests.Count);

        await Get("title=x&limit=60");
        await Get("title=x&limit=60&page=2");
        await Get("title=x&limit=60&sort=rating");
        await _fixture.Api.CreateLoggedInClient().GetAsync("/api/movies/search?title=x&limit=60");

        Assert.Equal(3, _tmdb.Requests.Count);
    }

    [Fact]
    public async Task A_higher_limit_only_loads_the_extra_pages()
    {
        _tmdb.RespondWithMovies(Movies(60));

        await Get("title=x&limit=20");
        await Get("title=x&limit=60");

        Assert.Equal(3, _tmdb.Requests.Count);
    }

    [Fact]
    public async Task The_same_search_by_several_users_at_once_asks_tmdb_once()
    {
        _tmdb.Respond(url =>
        {
            Thread.Sleep(300);
            return FakeTmdb.MoviePage(url, Movies(1), 1);
        });

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            _fixture.Api.CreateLoggedInClient().GetAsync("/api/movies/search?title=x")));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Single(_tmdb.Requests);
    }

    [Fact]
    public async Task Different_searches_do_not_share_a_cached_answer()
    {
        _tmdb.Respond(url => FakeTmdb.MoviePage(url, Movies(url.Query.Contains("query=one") ? 1 : 2), 1));

        Assert.Equal(1, (await Read<SearchResponse>(await Get("title=one"))).TotalResults);
        Assert.Equal(2, (await Read<SearchResponse>(await Get("title=two"))).TotalResults);
    }

    public static TheoryData<string> TemporaryFailures => ["500", "503", "429", "no connection", "too slow"];

    [Theory]
    [MemberData(nameof(TemporaryFailures))]
    public async Task A_temporary_tmdb_failure_goes_unnoticed(string failure)
    {
        var calls = 0;
        _tmdb.Respond(url => ++calls < 3 ? Fail(failure) : FakeTmdb.MoviePage(url, Movies(1), 1));

        Assert.Equal(HttpStatusCode.OK, (await Get("title=x")).StatusCode);
        Assert.Equal(3, calls);
    }

    [Theory]
    [InlineData("500", 3, "Our movie source TMDB is not responding right now. Please try again in a moment.")]
    [InlineData("no connection", 3, "Our movie source TMDB is not responding right now. Please try again in a moment.")]
    [InlineData("too slow", 3, "Our movie source TMDB is not responding right now. Please try again in a moment.")]
    [InlineData("total time is up", 1, "Our movie source TMDB is not responding right now. Please try again in a moment.")]
    [InlineData("not json", 1, "Our movie source TMDB is not responding right now. Please try again in a moment.")]
    [InlineData("429", 3, "Too many people are searching right now. Please try again in a few seconds.")]
    [InlineData("401", 1, "We cannot get any movies, at the moment. Please try again later")]
    public async Task A_lasting_tmdb_failure_gives_a_clear_message_and_is_not_cached(string failure, int expectedCalls, string message)
    {
        _tmdb.Respond(_ => Fail(failure));

        foreach (var path in new[] { "/api/movies/search?title=x", "/api/movies/1" })
        {
            _tmdb.Requests.Clear();
            var response = await _client.GetAsync(path);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal(message, (await Read<ProblemDetails>(response)).Detail);
            Assert.Equal(expectedCalls, _tmdb.Requests.Count);
        }

        _tmdb.RespondWithMovies(Movies(1));
        Assert.Equal(HttpStatusCode.OK, (await Get("title=x")).StatusCode);
    }

    [Fact]
    public async Task An_unexpected_error_does_not_show_technical_details()
    {
        _tmdb.Respond(_ => throw new InvalidOperationException("secret detail"));

        var response = await Get("title=x");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Something went wrong on our side. Please try again in a moment.", body);
        Assert.DoesNotContain("secret detail", body);
    }

    [Fact]
    public async Task Movie_requests_are_limited_per_user()
    {
        await using var api = _fixture.CreateApi(("RateLimits:MoviesPerMinute", "3"));
        api.Tmdb.RespondWithMovies(Movies(1));
        var client = api.CreateLoggedInClient();
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/movies/search?title=x")).StatusCode);

        foreach (var path in new[] { "/api/movies/search?title=x", "/api/movies/1" })
        {
            var response = await client.GetAsync(path);

            Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
            var seconds = response.Headers.RetryAfter!.Delta!.Value.TotalSeconds;
            Assert.InRange(seconds, 1, 60);
            Assert.StartsWith($"You are going a bit too fast. Please try again in {seconds} second", (await Read<ProblemDetails>(response)).Detail);
        }

        Assert.Equal(HttpStatusCode.OK, (await api.CreateLoggedInClient().GetAsync("/api/movies/search?title=x")).StatusCode);
    }

    [Theory]
    [InlineData("yearFrom=asdsadas", "YearFrom", "Year from must be a whole number.")]
    [InlineData("yearTo=2001.5", "YearTo", "Year to must be a whole number.")]
    [InlineData("genre=27&genre=horror", "Genre", "Genre must be a whole number.")]
    [InlineData("minRating=good", "MinRating", "Min. rating must be a number.")]
    [InlineData("minVotes=many", "MinVotes", "Min. reviews must be a whole number.")]
    [InlineData("anyGenre=maybe", "AnyGenre", "Any genre must be true or false.")]
    [InlineData("includeAdult=maybe", "IncludeAdult", "Include adult movies must be true or false.")]
    [InlineData("limit=all", "Limit", "Limit must be a whole number.")]
    [InlineData("minRating=10.1", "MinRating", "Min. rating must be between 0 and 10.")]
    [InlineData("minVotes=-1", "MinVotes", "Min. reviews cannot be negative.")]
    [InlineData("limit=501", "Limit", "You can show between 1 and 500 movies.")]
    [InlineData("page=0", "Page", "Page must be between 1 and 25.")]
    [InlineData("sort=title", "Sort", "Sort must be recommended, rating, votes, newest or oldest.")]
    public async Task Wrong_search_input_is_explained(string query, string field, string message)
    {
        var response = await Get("title=x&" + query);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal([message], (await Read<ValidationProblemDetails>(response)).Errors[field]);
    }

    [Fact]
    public async Task Years_go_from_1874_to_the_current_year()
    {
        var thisYear = DateTime.UtcNow.Year;
        _tmdb.RespondWithMovies(Movies(1));

        Assert.Equal(HttpStatusCode.OK, (await Get($"yearFrom=1874&yearTo={thisYear}")).StatusCode);
        foreach (var year in new[] { 1873, thisYear + 1 })
        {
            var errors = (await Read<ValidationProblemDetails>(await Get($"yearFrom={year}&yearTo={year}"))).Errors;
            Assert.Equal([$"Year from must be between 1874 and {thisYear}."], errors["YearFrom"]);
            Assert.Equal([$"Year to must be between 1874 and {thisYear}."], errors["YearTo"]);
        }
    }

    [Theory]
    [InlineData("""{"userName":"ab","password":"short"}""", "Username must be 3 to 32 characters long.", "Password must be 8 to 128 characters long.", "Password must contain at least one digit and one uppercase letter.")]
    [InlineData("""{"userName":"has space","password":"A-good-password1"}""", "Username can only contain letters, digits, '.', '_' and '-'.")]
    [InlineData("{}", "Username is required.", "Password is required.")]
    public async Task Wrong_login_input_is_explained(string json, params string[] messages)
    {
        var response = await _client.PostAsync("/api/auth/register", new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.Equal(messages, (await Read<ValidationProblemDetails>(response)).Errors.SelectMany(error => error.Value));
    }

    [Theory]
    [InlineData("not json", "application/json", HttpStatusCode.BadRequest)]
    [InlineData("", "application/json", HttpStatusCode.BadRequest)]
    [InlineData("userName=demo", "text/plain", HttpStatusCode.UnsupportedMediaType)]
    public async Task An_unreadable_request_is_explained(string body, string contentType, HttpStatusCode status)
    {
        var response = await _client.PostAsync("/api/auth/login", new StringContent(body, Encoding.UTF8, contentType));

        Assert.Equal(status, response.StatusCode);
        Assert.Equal(
            "The request could not be read. Send valid JSON, with the header Content-Type: application/json.",
            (await Read<ProblemDetails>(response)).Detail);
    }

    [Fact]
    public async Task Missing_login_and_unknown_address_are_explained()
    {
        Assert.Equal("This page does not exist.", (await Read<ProblemDetails>(await _client.GetAsync("/api/movies/abc"))).Detail);
        Assert.Equal("Please log in first.", (await Read<ProblemDetails>(await _fixture.Api.CreateClient().GetAsync("/api/genres"))).Detail);
    }

    private Task<HttpResponseMessage> Get(string query) => _client.GetAsync($"/api/movies/search?{query}");

    private static async Task<T> Read<T>(HttpResponseMessage response) => (await response.Content.ReadFromJsonAsync<T>())!;

    private static object[] Movies(int count) => [.. Enumerable.Range(1, count).Select(id => MovieTests.Movie(id))];

    private static HttpResponseMessage Fail(string failure) => failure switch
    {
        "no connection" => throw new HttpRequestException("Connection refused"),
        "too slow" => throw new TimeoutRejectedException(),
        "total time is up" => throw new TaskCanceledException("Timeout", new TimeoutException()),
        "not json" => new(HttpStatusCode.OK) { Content = new StringContent("<html>maintenance</html>") },
        _ => new((HttpStatusCode)int.Parse(failure))
    };
}
