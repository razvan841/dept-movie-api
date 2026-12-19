using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using MovieApi.Auth;
using MovieApi.Interactions;
using MovieApi.Movies;

namespace MovieApi.Tests;

[Collection("api")]
public class InteractionTests(ApiFixture fixture) : IAsyncLifetime
{
    private const int MissingMovie = 404;

    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        fixture.Api.ResetTmdb();
        fixture.Api.Tmdb.RespondWithDetails(MissingMovie);
        _client = await NewUser();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Theory]
    [InlineData("PUT", "/api/movies/1/like")]
    [InlineData("DELETE", "/api/movies/1/like")]
    [InlineData("GET", "/api/me/movies/like")]
    public async Task Interactions_need_a_login(string method, string path)
    {
        _client.DefaultRequestHeaders.Authorization = null;

        var response = await _client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("like")]
    [InlineData("dislike")]
    [InlineData("watchlist")]
    [InlineData("favorite")]
    public async Task An_interaction_can_be_added_and_removed_and_repeating_that_is_harmless(string type)
    {
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal([type], await Add(1, type));
            Assert.Equal([type], await Interactions(1));
            Assert.Equal([1], Ids(await List(type)));
        }

        for (var i = 0; i < 2; i++)
        {
            Assert.Empty(await Remove(1, type));
            Assert.Empty(await Interactions(1));
            Assert.Empty((await List(type)).Results);
        }
    }

    [Theory]
    [InlineData("like dislike", "dislike")]
    [InlineData("favorite dislike", "dislike")]
    [InlineData("like favorite watchlist dislike", "dislike watchlist")]
    [InlineData("dislike like", "like")]
    [InlineData("dislike watchlist favorite", "favorite watchlist")]
    [InlineData("like watchlist favorite", "favorite like watchlist")]
    public async Task Opposites_replace_each_other(string added, string expected)
    {
        await Add(2, "like");
        string[] left = [];
        foreach (var type in added.Split(' '))
            left = await Add(1, type);

        Assert.Equal(expected.Split(' '), left);
        Assert.Equal(left, await Interactions(1));
        Assert.Equal(["like"], await Interactions(2));
    }

    [Fact]
    public async Task Simultaneous_requests_never_store_opposites()
    {
        for (var movie = 1; movie <= 20; movie++)
        {
            string[] types = ["like", "dislike", "favorite", "like", "dislike"];
            var responses = await Task.WhenAll(types.Select(type => _client.PutAsync($"/api/movies/{movie}/{type}", null)));

            Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
            var stored = await Interactions(movie);
            Assert.True(stored is ["dislike"] || (stored.Length > 0 && !stored.Contains("dislike")), string.Join(", ", stored));
        }
    }

    [Fact]
    public async Task Users_only_see_and_change_their_own_interactions()
    {
        await Add(1, "like");
        var other = await NewUser();

        Assert.Empty((await other.GetFromJsonAsync<MovieDetails>("/api/movies/1"))!.Interactions);
        Assert.Empty((await other.GetFromJsonAsync<MovieListResponse>("/api/me/movies/like"))!.Results);
        await other.DeleteAsync("/api/movies/1/like");
        await other.PutAsync("/api/movies/1/dislike", null);

        Assert.Equal(["like"], await Interactions(1));
    }

    [Fact]
    public async Task A_list_shows_the_last_added_movie_first_in_pages_of_20()
    {
        for (var movie = 1; movie <= 21; movie++)
            await Add(movie, "watchlist");
        await Add(5, "watchlist");

        var first = await List("watchlist");
        var second = await List("watchlist?page=2");
        var third = await List("watchlist?page=3");

        Assert.Equal(Enumerable.Range(2, 20).Reverse(), Ids(first));
        Assert.Equal([1], Ids(second));
        Assert.Empty(third.Results);
        Assert.All([first, second, third], list => Assert.Equal((2, 21), (list.TotalPages, list.TotalResults)));
        Assert.Equal([1, 2, 3], new[] { first, second, third }.Select(list => list.Page));
    }

    [Fact]
    public async Task A_list_has_everything_the_page_shows()
    {
        await Add(1, "favorite");

        var movie = Assert.Single((await List("favorite")).Results);

        Assert.Equal(("Movie 1", new DateOnly(2000, 1, 1), "Plot 1"), (movie.Title, movie.ReleaseDate, movie.Overview));
        Assert.Equal((5.0, 100, "https://image.tmdb.org/t/p/w342/p.jpg"), (movie.Rating, movie.VoteCount, movie.PosterUrl));
        Assert.Equal(["Horror"], movie.Genres);
    }

    [Fact]
    public async Task A_list_leaves_out_movies_that_tmdb_removed()
    {
        await Add(1, "like");
        await Add(2, "like");
        fixture.Api.ResetTmdb();
        fixture.Api.Tmdb.RespondWithDetails(missing: 2);

        Assert.Equal([1], Ids(await List("like")));
    }

    [Fact]
    public async Task An_unknown_movie_is_not_found()
    {
        var response = await _client.PutAsync($"/api/movies/{MissingMovie}/like", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("This movie does not exist.", (await response.Content.ReadFromJsonAsync<ProblemDetails>())!.Detail);
        Assert.Empty((await List("like")).Results);
    }

    [Theory]
    [InlineData("PUT", "/api/movies/1/love", "type", "Choose like, dislike, watchlist or favorite.")]
    [InlineData("DELETE", "/api/movies/1/love", "type", "Choose like, dislike, watchlist or favorite.")]
    [InlineData("GET", "/api/me/movies/love", "type", "Choose like, dislike, watchlist or favorite.")]
    [InlineData("GET", "/api/me/movies/like?page=0", "page", "Page must be between 1 and 10000.")]
    [InlineData("GET", "/api/me/movies/like?page=10001", "page", "Page must be between 1 and 10000.")]
    [InlineData("GET", "/api/me/movies/like?page=two", "page", "Page must be a whole number.")]
    public async Task Wrong_input_is_explained(string method, string path, string field, string message)
    {
        var response = await _client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal([message], (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!.Errors[field]);
    }

    // For example after the database was emptied, while the browser still has a token.
    [Fact]
    public async Task A_user_that_no_longer_exists_has_to_log_in_again()
    {
        var response = await fixture.Api.CreateLoggedInClient().PutAsync("/api/movies/1/like", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Interactions_count_towards_the_request_limit()
    {
        await using var api = fixture.CreateApi(("RateLimits:MoviesPerMinute", "1"));
        api.Tmdb.RespondWithDetails(MissingMovie);
        var client = await NewUser(api);

        Assert.Equal(HttpStatusCode.OK, (await client.PutAsync("/api/movies/1/like", null)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PutAsync("/api/movies/1/like", null)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.DeleteAsync("/api/movies/1/like")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.GetAsync("/api/me/movies/like")).StatusCode);
    }

    private async Task<HttpClient> NewUser(ApiFactory? api = null)
    {
        var client = (api ?? fixture.Api).CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/auth/register", new { userName = $"user-{Guid.NewGuid():N}"[..20], password = "a-good-password" });
        var token = await response.Content.ReadFromJsonAsync<TokenResponse>();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token!.AccessToken);
        return client;
    }

    private async Task<string[]> Add(int movie, string type) => await Read(await _client.PutAsync($"/api/movies/{movie}/{type}", null));

    private async Task<string[]> Remove(int movie, string type) => await Read(await _client.DeleteAsync($"/api/movies/{movie}/{type}"));

    private static async Task<string[]> Read(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<string[]>())!;
    }

    private async Task<string[]> Interactions(int movie) =>
        (await _client.GetFromJsonAsync<MovieDetails>($"/api/movies/{movie}"))!.Interactions;

    private async Task<MovieListResponse> List(string typeAndPage) =>
        (await _client.GetFromJsonAsync<MovieListResponse>($"/api/me/movies/{typeAndPage}"))!;

    private static IEnumerable<int> Ids(MovieListResponse list) => list.Results.Select(movie => movie.Id);
}
