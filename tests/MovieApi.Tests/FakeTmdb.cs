using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.WebUtilities;
using MovieApi.Movies;

namespace MovieApi.Tests;

public record FakePerson(int Id, string Name, object[] Cast, object[] Crew);

public record FakeMovie(
    int Id, string Title = "", string Plot = "", int Genre = 0, double Rating = 6, int Votes = 0, bool Listed = true);

// Stands in for TMDB, so the tests never call the real API.
public class FakeTmdb : HttpMessageHandler
{
    private Func<Uri, HttpResponseMessage> _respond = Unexpected;

    public ConcurrentQueue<HttpRequestMessage> Requests { get; } = new();

    public void Reset()
    {
        _respond = Unexpected;
        Requests.Clear();
    }

    public void Respond(Func<Uri, HttpResponseMessage> respond) => _respond = respond;

    public void RespondWithMovies(IReadOnlyList<object> movies, int? totalResults = null) =>
        Respond(url => MoviePage(url, movies, totalResults ?? movies.Count));

    // Finds everyone whose name contains the text, in the given order.
    public void RespondWithPeople(params FakePerson[] people) => RespondWithPeople([], people);

    public void RespondWithPeople(IReadOnlyList<object> byTitle, FakePerson[] people) => Respond(url =>
    {
        if (url.AbsolutePath == "/3/search/movie")
            return MoviePage(url, byTitle, byTitle.Count);
        if (url.AbsolutePath == "/3/search/person")
        {
            var name = QueryHelpers.ParseQuery(url.Query)["query"].ToString();
            var found = people.Where(person => person.Name.Contains(name, StringComparison.OrdinalIgnoreCase)).ToList();
            return Ok(new { page = 1, results = found.Select(person => new { id = person.Id, name = person.Name }), total_pages = 1, total_results = found.Count });
        }

        var match = people.SingleOrDefault(person => url.AbsolutePath == $"/3/person/{person.Id}");
        if (match is not null)
            return Ok(new { id = match.Id, name = match.Name, movie_credits = new { cast = match.Cast, crew = match.Crew } });

        return url.AbsolutePath.StartsWith("/3/person/") ? new HttpResponseMessage(HttpStatusCode.NotFound) : Unexpected(url);
    });

    // Knows the details of every movie, except the missing one.
    public void RespondWithDetails(int missing) => Respond(url =>
    {
        var id = int.Parse(url.AbsolutePath.Replace("/3/movie/", ""));
        return id == missing ? new HttpResponseMessage(HttpStatusCode.NotFound) : Ok(new
        {
            id, title = $"Movie {id}", overview = $"Plot {id}", release_date = "2000-01-01", poster_path = "/p.jpg",
            vote_average = 5, vote_count = 100, genres = new[] { new { id = 27, name = "Horror" } },
            credits = new { cast = Array.Empty<object>(), crew = Array.Empty<object>() }
        });
    });

    // Discover returns the listed movies, and all movies have details.
    public void RespondWithLibrary(params FakeMovie[] movies) => Respond(url =>
    {
        if (url.AbsolutePath == "/3/discover/movie")
        {
            var listed = movies.Where(movie => movie.Listed).Select(movie => new
            {
                id = movie.Id, title = movie.Title, overview = movie.Plot, genre_ids = new[] { movie.Genre },
                vote_average = movie.Rating, vote_count = movie.Votes, adult = false
            }).ToList();
            return MoviePage(url, listed, listed.Count);
        }

        return movies.SingleOrDefault(movie => url.AbsolutePath == $"/3/movie/{movie.Id}") is not { } found
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : Ok(new
            {
                id = found.Id, title = found.Title, overview = found.Plot, genres = Genres.All.Where(genre => genre.Id == found.Genre),
                vote_average = found.Rating, vote_count = found.Votes, credits = new { cast = Array.Empty<object>(), crew = Array.Empty<object>() }
            });
    });

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Enqueue(request);
        return Task.FromResult(_respond(request.RequestUri!));
    }

    // Splits the movies into pages of 20, like TMDB does.
    public static HttpResponseMessage MoviePage(Uri url, IReadOnlyList<object> movies, int total)
    {
        var page = int.Parse(QueryHelpers.ParseQuery(url.Query)["page"]!);
        return Ok(new
        {
            page,
            results = movies.Skip((page - 1) * 20).Take(20),
            total_pages = (total + 19) / 20,
            total_results = total
        });
    }

    private static HttpResponseMessage Ok(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

    private static HttpResponseMessage Unexpected(Uri url) => throw new InvalidOperationException($"Unexpected TMDB call: {url}");
}
