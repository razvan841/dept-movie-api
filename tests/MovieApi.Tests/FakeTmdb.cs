using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace MovieApi.Tests;

public record FakePerson(int Id, string Name, object[] Cast, object[] Crew);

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

        var match = people.SingleOrDefault(person => url.AbsolutePath == $"/3/person/{person.Id}/movie_credits");
        return match is null ? Unexpected(url) : Ok(new { id = match.Id, cast = match.Cast, crew = match.Crew });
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
