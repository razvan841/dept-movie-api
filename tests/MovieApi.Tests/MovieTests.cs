using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using MovieApi.Models;

namespace MovieApi.Tests;

[Collection("api")]
public class MovieTests
{
    private const int Action = 28, Horror = 27;

    private readonly FakeTmdb _tmdb;
    private readonly HttpClient _client;

    public MovieTests(ApiFixture fixture)
    {
        fixture.Api.ResetTmdb();
        _tmdb = fixture.Api.Tmdb;
        _client = fixture.Api.CreateLoggedInClient();
    }

    [Theory]
    [InlineData("/api/movies/search?title=batman")]
    [InlineData("/api/movies/1")]
    [InlineData("/api/genres")]
    public async Task Movie_endpoints_need_a_login(string path)
    {
        _client.DefaultRequestHeaders.Authorization = null;

        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync(path)).StatusCode);
        Assert.Empty(_tmdb.Requests);
    }

    [Fact]
    public async Task A_title_uses_tmdbs_text_search()
    {
        _tmdb.RespondWithMovies([]);

        await Search("title=" + Uri.EscapeDataString("tom & jerry?page=9") + "&yearFrom=1992&yearTo=1992");

        var request = Assert.Single(_tmdb.Requests);
        Assert.Equal("https://api.themoviedb.org/3/search/movie", request.RequestUri!.GetLeftPart(UriPartial.Path));
        Assert.Equal(
            new() { ["query"] = "tom & jerry?page=9", ["primary_release_year"] = "1992", ["include_adult"] = "false", ["page"] = "1" },
            Parameters(request));
        Assert.Equal($"Bearer {ApiFactory.TmdbToken}", request.Headers.Authorization!.ToString());
    }

    [Theory]
    [InlineData("", "27,35")]
    [InlineData("&anyGenre=true", "27|35")]
    public async Task Without_a_title_or_person_tmdbs_discover_applies_the_filters(string extra, string genres)
    {
        _tmdb.RespondWithMovies([]);

        await Search("yearFrom=1990&yearTo=1999&genre=27&genre=35&minRating=7.5&minVotes=1000&includeAdult=true" + extra);

        var request = Assert.Single(_tmdb.Requests);
        Assert.Equal("https://api.themoviedb.org/3/discover/movie", request.RequestUri!.GetLeftPart(UriPartial.Path));
        Assert.Equal(
            new()
            {
                ["primary_release_date.gte"] = "1990-01-01",
                ["primary_release_date.lte"] = "1999-12-31",
                ["with_genres"] = genres,
                ["vote_average.gte"] = "7.5",
                ["vote_count.gte"] = "1000",
                ["include_adult"] = "true",
                ["page"] = "1"
            },
            Parameters(request));
    }

    [Theory]
    [InlineData("")]
    [InlineData("title=&actor=&director=")]
    [InlineData("title=%20&actor=%20&director=%20")]
    [InlineData("sort=votes&limit=50&anyGenre=true")]
    public async Task A_search_without_filters_returns_the_most_popular_movies(string query)
    {
        _tmdb.RespondWithMovies([Movie(1)]);

        Assert.Equal([1], Ids(await Search(query)));
        var request = Assert.Single(_tmdb.Requests);
        Assert.Equal("/3/discover/movie", request.RequestUri!.AbsolutePath);
        Assert.Equal(new() { ["include_adult"] = "false", ["page"] = "1" }, Parameters(request));
    }

    [Theory]
    [InlineData("yearFrom=2000")]
    [InlineData("yearTo=2000")]
    [InlineData("genre=27")]
    [InlineData("minRating=7")]
    [InlineData("minVotes=10")]
    public async Task One_filter_is_enough_to_search(string query)
    {
        _tmdb.RespondWithMovies([Movie(1)]);

        Assert.Equal([1], Ids(await Search(query)));
        Assert.Equal("/3/discover/movie", Assert.Single(_tmdb.Requests).RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task Search_formats_the_movie_for_presentation()
    {
        _tmdb.RespondWithMovies([
            Movie(1, rating: 8.4, genres: [Action, Horror, 999999], date: "2010-07-15", poster: "/poster.jpg"),
            Movie(2, date: "", poster: null)
        ]);

        var response = await Search("title=x");

        var known = response.Results[0];
        Assert.Equal(("Movie 1", new DateOnly(2010, 7, 15), "Plot 1", 8.4, 100), (known.Title, known.ReleaseDate, known.Overview, known.Rating, known.VoteCount));
        Assert.Equal(["Action", "Horror"], known.Genres);
        Assert.Equal("https://image.tmdb.org/t/p/w342/poster.jpg", known.PosterUrl);
        Assert.Null(response.Results[1].ReleaseDate);
        Assert.Null(response.Results[1].PosterUrl);
    }

    [Fact]
    public async Task A_title_with_filters_only_uses_the_title_search()
    {
        _tmdb.RespondWithMovies([Movie(1, genres: [Horror]), Movie(2, genres: [Action]), Movie(3, genres: [Horror])]);

        var response = await Search("title=%20night%20&genre=27&yearFrom=1990&minVotes=1");

        Assert.Equal([1, 3], Ids(response));
        Assert.Equal((2, 2), (response.TotalResults, response.TotalMatches));
        Assert.Equal("/3/search/movie", Assert.Single(_tmdb.Requests).RequestUri!.AbsolutePath);
    }

    [Theory]
    [InlineData("actor=an%20actor", new[] { 4, 1, 2 })]
    [InlineData("director=a%20director", new[] { 4, 3, 1 })]
    [InlineData("actor=an%20actor&director=a%20director", new[] { 4, 1 })]
    [InlineData("actor=an%20actor&director=a%20director&genre=27", new[] { 1 })]
    public async Task An_actor_and_director_filter_the_movies_found_by_title(string query, int[] expected)
    {
        _tmdb.RespondWithPeople(
            byTitle: [Movie(4), Movie(3), Movie(1, genres: [Horror]), Movie(2), Movie(5)],
            [
                new FakePerson(1, "An Actor", Cast: [Movie(1), Movie(2), Movie(4), Movie(9)], Crew: [Movie(5, job: "Director")]),
                new FakePerson(2, "A Director", Cast: [Movie(2)], Crew: [
                    Movie(1, job: "Director"), Movie(3, job: "Director"), Movie(4, job: "Director"), Movie(5, job: "Writer"), Movie(9, job: "Director")
                ])
            ]);

        var response = await Search("title=x&" + query);

        Assert.Equal(expected, Ids(response));
        Assert.Equal(expected.Length, response.TotalMatches);
    }

    [Theory]
    [InlineData("", new[] { 1, 2, 3, 4 })]
    [InlineData("&sort=rating", new[] { 3, 4, 1, 2 })]
    [InlineData("&sort=votes", new[] { 2, 4, 1, 3 })]
    [InlineData("&sort=newest", new[] { 3, 1, 4, 2 })]
    [InlineData("&sort=oldest", new[] { 4, 1, 3, 2 })]
    public async Task Results_can_be_sorted(string sort, int[] expected)
    {
        _tmdb.RespondWithMovies([
            Movie(1, rating: 7, votes: 20, date: "2005-05-05"),
            Movie(2, rating: 6.9, votes: 500, date: ""),
            Movie(3, rating: 9, votes: 1, date: "2005-12-31"),
            Movie(4, rating: 7, votes: 30, date: "1999-01-01")
        ]);

        Assert.Equal(expected, Ids(await Search("title=x" + sort)));
    }

    [Fact]
    public async Task Sorting_covers_all_pages()
    {
        _tmdb.RespondWithMovies([.. Enumerable.Range(1, 30).Select(id => Movie(id, votes: id))]);

        Assert.Equal(Enumerable.Range(1, 10).Reverse(), Ids(await Search("title=x&sort=votes&page=2")));
    }

    [Theory]
    [InlineData("&genre=27", new[] { 1, 2 })]
    [InlineData("&genre=27&genre=28", new[] { 1 })]
    [InlineData("&genre=27&genre=28&anyGenre=true", new[] { 1, 2, 3 })]
    [InlineData("&genre=27&genre=37&anyGenre=true", new[] { 1, 2 })]
    [InlineData("&minVotes=0&anyGenre=true", new[] { 1, 2, 3, 4 })]
    [InlineData("&minRating=7", new[] { 1, 3 })]
    [InlineData("&genre=27&minRating=7", new[] { 1 })]
    [InlineData("&genre=37", new int[0])]
    [InlineData("&minVotes=100", new[] { 1, 2 })]
    [InlineData("&yearFrom=2005", new[] { 2, 3 })]
    [InlineData("&yearTo=2005", new[] { 1, 2 })]
    [InlineData("&yearFrom=2000&yearTo=2009", new[] { 2 })]
    [InlineData("&yearFrom=2005&yearTo=2005&minVotes=1", new[] { 2 })]
    [InlineData("&minRating=1", new[] { 1, 2, 3 })]
    [InlineData("&minRating=1&includeAdult=true", new[] { 1, 2, 3, 5 })]
    public async Task Filters_apply_to_a_title_search(string filter, int[] expected)
    {
        _tmdb.RespondWithMovies([
            Movie(1, rating: 7, genres: [Action, Horror], date: "1999-12-31", votes: 100),
            Movie(2, rating: 6.9, genres: [Horror], date: "2005-01-01", votes: 5000),
            Movie(3, rating: 9, genres: [Action], date: "2010-06-01", votes: 99),
            Movie(4, rating: 0, genres: [], date: "", votes: 0),
            Movie(5, rating: 1, genres: [], date: "", votes: 0, adult: true)
        ]);

        var response = await Search("title=x" + filter);

        Assert.Equal(expected, Ids(response));
        Assert.Equal(expected.Length, response.TotalResults);
    }

    [Fact]
    public async Task Results_come_in_pages_of_20_after_filtering()
    {
        _tmdb.RespondWithMovies([.. Enumerable.Range(1, 600).Select(id => Movie(id, genres: [id % 2 == 0 ? Horror : Action]))]);

        var last = await Search("title=x&genre=27&limit=50&page=3");

        Assert.Equal(Enumerable.Range(41, 10).Select(i => i * 2), Ids(last));
        Assert.Equal((3, 3, 50), (last.Page, last.TotalPages, last.TotalResults));
    }

    // The movies have 1 to 600 reviews, in that order, on 30 pages.
    [Theory]
    [InlineData("minVotes=1", 100, null, 5)]
    [InlineData("minVotes=11", 100, null, 10)]
    [InlineData("minVotes=11&limit=500", 500, null, 26)]
    [InlineData("minVotes=301&limit=20", 20, null, 21)]
    [InlineData("minVotes=501", 100, 100, 30)]
    [InlineData("minVotes=591", 10, 10, 30)]
    [InlineData("minVotes=601", 0, 0, 30)]
    public async Task A_filtered_title_search_continues_until_there_are_enough_movies(string filter, int shown, int? total, int expectedCalls)
    {
        _tmdb.RespondWithMovies([.. Enumerable.Range(1, 600).Select(id => Movie(id, votes: id))]);

        var response = await Search("title=x&" + filter);

        Assert.Equal((shown, total), (response.TotalResults, response.TotalMatches));
        Assert.Equal(expectedCalls, _tmdb.Requests.Count);
    }

    [Theory]
    [InlineData(9980, 9980)]
    [InlineData(10000, null)]
    public async Task The_total_is_unknown_when_tmdb_stopped_counting(int movies, int? total)
    {
        _tmdb.RespondWithMovies([.. Enumerable.Range(1, movies).Select(id => Movie(id))]);

        var response = await Search("limit=20");

        Assert.Equal((20, total), (response.TotalResults, response.TotalMatches));
    }

    [Theory]
    [InlineData("title=x", 5, 100)]
    [InlineData("title=x&limit=1", 1, 1)]
    [InlineData("title=x&limit=50", 3, 50)]
    [InlineData("title=x&limit=500", 25, 500)]
    [InlineData("yearFrom=1990&limit=50", 3, 50)]
    public async Task The_limit_decides_how_many_movies_are_shown(string query, int expectedCalls, int expectedMovies)
    {
        _tmdb.RespondWithMovies([.. Enumerable.Range(1, 600).Select(id => Movie(id))]);

        var response = await Search(query);

        Assert.Equal((expectedMovies, 600), (response.TotalResults, response.TotalMatches));
        Assert.Equal(Enumerable.Range(1, expectedCalls), _tmdb.Requests.Select(request => int.Parse(Parameters(request)["page"])).Order());
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(20, 1)]
    [InlineData(21, 2)]
    public async Task Search_only_requests_pages_that_exist(int movies, int expectedCalls)
    {
        _tmdb.RespondWithMovies([.. Enumerable.Range(1, movies).Select(id => Movie(id))]);

        Assert.Equal(movies, (await Search("title=x")).TotalResults);
        Assert.Equal(expectedCalls, _tmdb.Requests.Count);
    }

    [Fact]
    public async Task Movies_that_tmdb_returns_twice_are_shown_once()
    {
        _tmdb.RespondWithMovies([.. Enumerable.Range(1, 20).Append(20).Append(21).Select(id => Movie(id))]);

        Assert.Equal(21, (await Search("title=x")).TotalResults);
    }

    [Fact]
    public async Task Repeated_movies_are_replaced_with_movies_from_the_next_page()
    {
        // Page 2 repeats five movies of page 1, so two pages only hold 35 different movies.
        _tmdb.RespondWithMovies([.. Enumerable.Range(1, 20).Concat(Enumerable.Range(1, 5)).Concat(Enumerable.Range(21, 60)).Select(id => Movie(id))]);

        Assert.Equal(40, (await Search("title=x&limit=40")).TotalResults);
        Assert.Equal(3, _tmdb.Requests.Count);
    }

    [Fact]
    public async Task An_actor_search_returns_the_movies_they_played_in_with_the_most_reviewed_first()
    {
        _tmdb.RespondWithPeople(new FakePerson(1, "Tom Hanks",
            Cast: [Movie(1, votes: 10), Movie(2, votes: 30), Movie(2, votes: 30), Movie(3, votes: 20), Movie(4, votes: 99, adult: true)],
            Crew: [Movie(5, job: "Producer"), Movie(6, job: "Director")]));

        var response = await Search("actor=hanks&limit=2");

        Assert.Equal([2, 3], Ids(response));
        Assert.Equal((2, 3), (response.TotalResults, response.TotalMatches));
        Assert.Equal(("Tom Hanks", null), (response.Actor, response.Director));
    }

    [Fact]
    public async Task A_director_search_leaves_out_movies_where_they_had_another_job()
    {
        _tmdb.RespondWithPeople(new FakePerson(1, "Steven Spielberg",
            Cast: [Movie(1)],
            Crew: [Movie(2, job: "Director"), Movie(2, job: "Writer"), Movie(3, job: "Producer")]));

        var response = await Search("director=steven%20spielberg");

        Assert.Equal([2], Ids(response));
        Assert.Equal((null, "Steven Spielberg"), (response.Actor, response.Director));
    }

    [Theory]
    [InlineData("", new[] { 1, 2 })]
    [InlineData("&yearFrom=2005&yearTo=2010", new[] { 2 })]
    [InlineData("&minVotes=1000", new int[0])]
    public async Task Actor_director_and_filters_can_be_combined(string extra, int[] expected)
    {
        _tmdb.RespondWithPeople(
            new FakePerson(1, "An Actor", Cast: [Movie(1), Movie(2), Movie(3)], Crew: []),
            new FakePerson(2, "A Director", Cast: [], Crew: [
                Movie(1, job: "Director", date: "2001-04-25", votes: 900),
                Movie(2, job: "Director", date: "2007-01-01", votes: 100),
                Movie(4, job: "Director")
            ]));

        Assert.Equal(expected, Ids(await Search("actor=an%20actor&director=a%20director" + extra)));
    }

    [Fact]
    public async Task People_with_the_same_name_are_told_apart_by_their_role()
    {
        _tmdb.RespondWithPeople(
            new FakePerson(1, "Steve McQueen", Cast: [Movie(1, votes: 3000)], Crew: []),
            new FakePerson(2, "Steve McQueen", Cast: [Movie(2, votes: 5)], Crew: [Movie(3, job: "Director", votes: 9000)]));

        Assert.Equal([1, 2], (await Search("actor=steve%20mcqueen")).ActorChoices.Select(person => person.Id));
        Assert.Equal([3], Ids(await Search("director=steve%20mcqueen")));
    }

    [Fact]
    public async Task A_full_name_comes_before_a_more_famous_similar_name()
    {
        _tmdb.RespondWithPeople(
            new FakePerson(1, "Jordan Peele Smith", Cast: [Movie(1, votes: 9000)], Crew: []),
            new FakePerson(2, "Jordan Peele", Cast: [Movie(2, votes: 5)], Crew: []));

        Assert.Equal([2, 1], (await Search("actor=jordan%20peele")).ActorChoices.Select(person => person.Id));
        Assert.Equal([1, 2], (await Search("actor=jordan")).ActorChoices.Select(person => person.Id));
    }

    private static readonly FakePerson[] Hanks =
    [
        new(1, "Colin Hanks", Cast: [Movie(1, votes: 50)], Crew: []),
        new(2, "Tom Hanks", Cast: [
            Movie(2, votes: 10), Movie(3, votes: 400), Movie(4, votes: 300), Movie(5, votes: 200), Movie(6, votes: 999, adult: true)
        ], Crew: [Movie(7, job: "Director")]),
        new(3, "Jim Hanks", Cast: [], Crew: [Movie(8, job: "Director"), Movie(9, job: "Writer")]),
        new(4, "Not In Movies Hanks", Cast: [], Crew: []),
        new(5, "Someone Else", Cast: [], Crew: [Movie(4, job: "Director"), Movie(10, job: "Director")])
    ];

    [Theory]
    [InlineData("actor=hanks", new[] { 2, 1 }, new int[0])]
    [InlineData("director=hanks", new int[0], new[] { 2, 3 })]
    [InlineData("actor=hanks&sort=rating&limit=5&title=%20", new[] { 2, 1 }, new int[0])]
    [InlineData("actor=hanks&title=x", new[] { 2, 1 }, new int[0])]
    [InlineData("actor=hanks&yearTo=2020", new[] { 2, 1 }, new int[0])]
    [InlineData("director=hanks&genre=27&minRating=1&minVotes=0", new int[0], new[] { 2, 3 })]
    [InlineData("actor=hanks&director=hanks", new[] { 2, 1 }, new[] { 2, 3 })]
    [InlineData("actor=hanks&director=hanks&title=x&yearFrom=1990&genre=27&minRating=1&minVotes=1", new[] { 2, 1 }, new[] { 2, 3 })]
    [InlineData("actor=hanks&actorId=1&director=hanks", new int[0], new[] { 2, 3 })]
    [InlineData("actor=hanks&director=hanks&directorId=3", new[] { 2, 1 }, new int[0])]
    [InlineData("actor=tom%20hanks&director=hanks", new int[0], new[] { 2, 3 })]
    public async Task A_name_that_fits_several_people_asks_who_is_meant(string query, int[] actors, int[] directors)
    {
        _tmdb.RespondWithPeople(Hanks);

        var response = await Search(query);

        Assert.Equal(actors, response.ActorChoices.Select(person => person.Id));
        Assert.Equal(directors, response.DirectorChoices.Select(person => person.Id));
        Assert.Empty(response.Results);
        Assert.Equal((null, null), (response.Actor, response.Director));
    }

    [Fact]
    public async Task The_people_to_pick_from_come_with_their_best_known_movies()
    {
        _tmdb.RespondWithPeople(Hanks);

        var tom = (await Search("actor=hanks")).ActorChoices[0];

        Assert.Equal(("Tom Hanks", 4), (tom.Name, tom.MovieCount));
        Assert.Equal(["Movie 3", "Movie 4", "Movie 5"], tom.KnownFor);
    }

    [Theory]
    [InlineData("actor=tom%20hanks")]
    [InlineData("actor=tom%20hanks&title=x")]
    [InlineData("actor=hanks&actorId=2&minVotes=0")]
    [InlineData("actor=tom%20hanks&director=jim%20hanks")]
    [InlineData("actorId=2")]
    [InlineData("actor=hanks&actorId=2&director=hanks&directorId=3")]
    public async Task Nobody_is_asked_when_everyone_is_known(string query)
    {
        _tmdb.RespondWithPeople(byTitle: [Movie(3)], Hanks);

        var response = await Search(query);

        Assert.Empty(response.ActorChoices);
        Assert.Empty(response.DirectorChoices);
        Assert.Equal("Tom Hanks", response.Actor);
    }

    [Theory]
    [InlineData("actorId=1", new[] { 1 })]
    [InlineData("actor=hanks&actorId=1", new[] { 1 })]
    [InlineData("actor=hanks&actorId=1&minVotes=51", new int[0])]
    [InlineData("director=hanks&directorId=3", new[] { 8 })]
    [InlineData("actor=hanks&actorId=2&director=hanks&directorId=5", new[] { 4 })]
    public async Task A_picked_person_is_found_by_their_id(string query, int[] expected)
    {
        _tmdb.RespondWithPeople(Hanks);

        Assert.Equal(expected, Ids(await Search(query)));
    }

    [Theory]
    [InlineData("actor=nobody", "Actor", "No actor named \"nobody\" was found.")]
    [InlineData("director=nobody", "Director", "No director named \"nobody\" was found.")]
    [InlineData("director=only%20acts", "Director", "No director named \"only acts\" was found.")]
    [InlineData("directorId=1", "Director", "No director named \"1\" was found.")]
    [InlineData("actorId=99", "Actor", "No actor named \"99\" was found.")]
    public async Task An_unknown_person_gives_a_clear_message(string query, string field, string message)
    {
        _tmdb.RespondWithPeople(new FakePerson(1, "Only Acts", Cast: [Movie(1)], Crew: []));

        var response = await _client.GetAsync($"/api/movies/search?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Equal([message], problem!.Errors[field]);
    }

    [Theory]
    [InlineData("yearFrom=abc")]
    [InlineData("yearFrom=1873")]
    [InlineData("yearTo=3000")]
    [InlineData("yearFrom=2001&yearTo=2000")]
    [InlineData("genre=horror")]
    [InlineData("genre=27&genre=horror")]
    [InlineData("sort=title")]
    [InlineData("minRating=-0.1")]
    [InlineData("minRating=10.1")]
    [InlineData("minRating=NaN")]
    [InlineData("minVotes=-1")]
    [InlineData("anyGenre=maybe")]
    [InlineData("includeAdult=maybe")]
    [InlineData("limit=0")]
    [InlineData("limit=501")]
    [InlineData("page=0")]
    [InlineData("page=26")]
    public async Task Invalid_search_is_rejected_without_calling_tmdb(string query)
    {
        var response = await _client.GetAsync($"/api/movies/search?title=x&{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Empty(_tmdb.Requests);
    }

    [Theory]
    [InlineData("title")]
    [InlineData("actor")]
    [InlineData("director")]
    public async Task Overlong_text_is_rejected(string parameter)
    {
        var response = await _client.GetAsync($"/api/movies/search?{parameter}={new string('x', 101)}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_tmdb.Requests);
    }

    [Fact]
    public async Task Details_are_formatted_for_presentation()
    {
        _tmdb.Respond(_ => Json("""
            {
              "id": 27205, "title": "Inception", "tagline": "Your mind is the scene of the crime.", "overview": "A thief.",
              "release_date": "2010-07-15", "runtime": 148, "poster_path": "/p.jpg", "vote_average": 8.4, "vote_count": 39000,
              "genres": [{ "id": 28, "name": "Action" }, { "id": 878, "name": "Science Fiction" }],
              "credits": {
                "cast": [{ "id": 6193, "name": "Leonardo DiCaprio" }, { "id": 27578, "name": "Elliot Page" }],
                "crew": [{ "id": 1, "name": "Writer", "job": "Screenplay" }, { "id": 525, "name": "Christopher Nolan", "job": "Director" }]
              }
            }
            """));

        var movie = await _client.GetFromJsonAsync<MovieDetails>("/api/movies/27205");

        Assert.Equal("https://api.themoviedb.org/3/movie/27205?append_to_response=credits", Assert.Single(_tmdb.Requests).RequestUri!.ToString());
        Assert.Equal(("Inception", 148, new DateOnly(2010, 7, 15)), (movie!.Title, movie.RuntimeMinutes, movie.ReleaseDate));
        Assert.Equal(["Action", "Science Fiction"], movie.Genres);
        Assert.Equal([new(525, "Christopher Nolan")], movie.Directors);
        Assert.Equal([new(6193, "Leonardo DiCaprio"), new(27578, "Elliot Page")], movie.Cast);
    }

    [Theory]
    [InlineData("", "ABCDEFGHIJ")]
    [InlineData("?actor=", "ABCDEFGHIJ")]
    [InlineData("?actor=l", "ABCDEFGHIJL")]
    [InlineData("?actor=B", "ABCDEFGHIJ")]
    [InlineData("?actor=Z", "ABCDEFGHIJ")]
    public async Task Details_show_ten_actors_and_the_one_you_searched_for(string query, string expected)
    {
        // A plays two roles, so they are in the list twice.
        var cast = string.Join(',', "AABCDEFGHIJKLM".Select(name => $$"""{ "id": {{(int)name}}, "name": "{{name}}" }"""));
        _tmdb.Respond(_ => Json($$"""
            {
              "id": 1, "title": "Big cast", "vote_average": 0, "vote_count": 0, "genres": [],
              "credits": { "cast": [{{cast}}], "crew": [] }
            }
            """));

        var movie = await _client.GetFromJsonAsync<MovieDetails>("/api/movies/1" + query);

        Assert.Equal(expected, string.Concat(movie!.Cast.Select(person => person.Name)));
    }

    [Fact]
    public async Task Details_cope_with_missing_information()
    {
        _tmdb.Respond(_ => Json("""
            {
              "id": 1, "title": "Unknown", "tagline": "", "overview": "", "release_date": "", "runtime": 0, "poster_path": null,
              "vote_average": 0, "vote_count": 0, "genres": [], "credits": { "cast": [], "crew": [] }
            }
            """));

        var movie = await _client.GetFromJsonAsync<MovieDetails>("/api/movies/1");

        Assert.Null(movie!.ReleaseDate);
        Assert.Null(movie.RuntimeMinutes);
        Assert.Null(movie.PosterUrl);
        Assert.Empty(movie.Directors);
    }

    [Fact]
    public async Task Unknown_movie_is_not_found()
    {
        _tmdb.Respond(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/movies/1")).StatusCode);
    }

    [Theory]
    [InlineData("/", "text/html")]
    [InlineData("/movie.html", "text/html")]
    [InlineData("/my-movies.html", "text/html")]
    [InlineData("/common.js", "text/javascript")]
    [InlineData("/app.js", "text/javascript")]
    [InlineData("/movie.js", "text/javascript")]
    [InlineData("/my-movies.js", "text/javascript")]
    public async Task The_pages_themselves_are_public_and_never_outdated(string path, string contentType)
    {
        _client.DefaultRequestHeaders.Authorization = null;

        var response = await _client.GetAsync(path);

        Assert.True(response.Headers.CacheControl?.NoCache);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(contentType, response.Content.Headers.ContentType?.MediaType);
    }

    private async Task<SearchResponse> Search(string query) =>
        (await _client.GetFromJsonAsync<SearchResponse>($"/api/movies/search?{query}"))!;

    private static IEnumerable<int> Ids(SearchResponse response) => response.Results.Select(movie => movie.Id);

    private static Dictionary<string, string> Parameters(HttpRequestMessage request) =>
        QueryHelpers.ParseQuery(request.RequestUri!.Query).ToDictionary(pair => pair.Key, pair => pair.Value.ToString());

    public static object Movie(
        int id, double rating = 5, int[]? genres = null, string date = "2000-01-01", string? poster = "/p.jpg",
        int votes = 100, bool adult = false, string? title = null, string? job = null) => new
    {
        id, title = title ?? $"Movie {id}", overview = $"Plot {id}", release_date = date, poster_path = poster,
        genre_ids = genres ?? [], vote_average = rating, vote_count = votes, adult, job
    };

    private static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
