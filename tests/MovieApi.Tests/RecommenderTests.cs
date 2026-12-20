using System.Net;
using System.Net.Http.Json;
using MovieApi.Models;

namespace MovieApi.Tests;

[Collection("api")]
public class RecommenderTests(ApiFixture fixture) : IAsyncLifetime
{
    private const int Horror = 27, Comedy = 35;

    private const string Cooking = "A cook opens a restaurant.";
    // These two are about the same thing, without sharing a word that matters.
    private const string Space = "A crew of astronauts travels through space.";
    private const string AlsoSpace = "A spaceship flies to a distant planet.";

    private readonly FakeTmdb _tmdb = fixture.Api.Tmdb;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        fixture.Api.ResetTmdb();
        _client = await fixture.Api.CreateRegisteredClientAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Without_feedback_the_reviews_decide_and_few_reviews_hardly_count()
    {
        _tmdb.RespondWithLibrary(
            new(1, Rating: 10, Votes: 2), new(2, Rating: 1, Votes: 2), new(3, Rating: 7, Votes: 5000), new(4, Rating: 8, Votes: 5000), new(5, Rating: 4, Votes: 5000));

        Assert.Equal([4, 3, 1, 2, 5], await Recommended());
        Assert.Single(_tmdb.Requests);
    }

    // Movies 1 and 2 only differ in one thing, and movie 2 has it in common with the favorite, movie 9.
    public static TheoryData<string, FakeMovie, FakeMovie, FakeMovie> Features => new()
    {
        { "genre", new(1, Genre: Comedy), new(2, Genre: Horror), new(9, Genre: Horror) },
        { "plot", new(1, Plot: Cooking), new(2, Plot: Space), new(9, Plot: AlsoSpace) },
        { "very long plot", new(1, Plot: Cooking), new(2, Plot: Space), new(9, Plot: string.Concat(Enumerable.Repeat(AlsoSpace, 200))) },
        { "title", new(1, "Paddington"), new(2, "Batman Returns"), new(9, "Batman") }
    };

    [Theory]
    [MemberData(nameof(Features))]
    public async Task Every_feature_moves_similar_movies_up(string feature, FakeMovie different, FakeMovie similar, FakeMovie favorite)
    {
        _tmdb.RespondWithLibrary(different, similar, favorite with { Listed = false });
        Assert.Equal([1, 2], await Recommended());

        await Add(9, "favorite");

        Assert.True((await Recommended()).SequenceEqual([2, 1]), feature);
    }

    [Fact]
    public async Task Search_results_need_no_extra_requests()
    {
        _tmdb.RespondWithLibrary(new(1, Genre: Comedy), new(2, Genre: Horror), new(9, Genre: Horror, Listed: false));
        await Add(9, "favorite");
        _tmdb.Requests.Clear();

        Assert.Equal([2, 1], await Recommended());
        Assert.Single(_tmdb.Requests);
    }

    [Theory]
    [InlineData("like", "watchlist", new[] { 1, 2 })]
    [InlineData("like", "favorite", new[] { 2, 1 })]
    [InlineData("dislike", "watchlist", new[] { 2, 1 })]
    public async Task Stronger_feedback_counts_more(string aboutHorror, string aboutComedy, int[] expected)
    {
        _tmdb.RespondWithLibrary(
            new(1, Genre: Horror), new(2, Genre: Comedy), new(8, Genre: Horror, Listed: false), new(9, Genre: Comedy, Listed: false));
        await Add(8, aboutHorror);
        await Add(9, aboutComedy);

        Assert.Equal(expected, await Recommended());
    }

    [Fact]
    public async Task Taste_counts_more_when_there_is_more_feedback()
    {
        FakeMovie[] favorites = [.. Enumerable.Range(10, 12).Select(id => new FakeMovie(id, Genre: Horror, Listed: false))];
        _tmdb.RespondWithLibrary(
            [new(1, Genre: Comedy, Rating: 9, Votes: 50000), new(2, Genre: Horror, Rating: 5, Votes: 50000), .. favorites]);

        await Add(10, "favorite");
        Assert.Equal([1, 2], await Recommended());

        foreach (var favorite in favorites)
            await Add(favorite.Id, "favorite");
        Assert.Equal([2, 1], await Recommended());
    }

    [Fact]
    public async Task Reviews_always_keep_some_influence()
    {
        // With 60 favorites, taste would count for 92% and put the badly reviewed movie first. It stops at 80%.
        FakeMovie[] favorites = [.. Enumerable.Range(10, 60).Select(id => new FakeMovie(id, "Batman", Genre: Horror, Listed: false))];
        _tmdb.RespondWithLibrary(
            [new(1, "Superman", Genre: Horror, Rating: 9.9, Votes: 50000), new(2, "Batman", Genre: Horror, Rating: 1, Votes: 50000), .. favorites]);

        foreach (var favorite in favorites)
            await Add(favorite.Id, "favorite");

        Assert.Equal([1, 2], await Recommended());
    }

    [Fact]
    public async Task Recommendations_are_personal()
    {
        _tmdb.RespondWithLibrary(new(1, Genre: Comedy), new(2, Genre: Horror), new(9, Genre: Horror, Listed: false));
        await Add(9, "favorite");
        var other = await fixture.Api.CreateRegisteredClientAsync();

        Assert.Equal([2, 1], await Recommended());
        Assert.Equal([1, 2], await Recommended(other));
    }

    [Fact]
    public async Task Feedback_on_a_movie_that_TMDB_removed_is_ignored()
    {
        _tmdb.RespondWithLibrary(new(1, Genre: Horror), new(9, Genre: Horror, Listed: false));
        await Add(9, "favorite");

        fixture.Api.ResetTmdb();
        _tmdb.RespondWithLibrary(new(1, Genre: Horror), new(2, Genre: Comedy, Rating: 8, Votes: 100));

        Assert.Equal([2, 1], await Recommended());
    }

    private async Task Add(int movie, string type) =>
        Assert.Equal(HttpStatusCode.OK, (await _client.PutAsync($"/api/movies/{movie}/{type}", null)).StatusCode);

    private async Task<IEnumerable<int>> Recommended(HttpClient? client = null) =>
        (await (client ?? _client).GetFromJsonAsync<SearchResponse>("/api/movies/search?minVotes=0&sort=recommended"))!.Results.Select(movie => movie.Id);
}
