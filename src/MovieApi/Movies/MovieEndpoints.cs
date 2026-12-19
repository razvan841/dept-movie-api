using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using MovieApi.Auth;
using MovieApi.Interactions;

namespace MovieApi.Movies;

// The choices are only filled in when several people have the name, so the user has to pick one first. There are no results then.
public record SearchResponse(
    MovieSummary[] Results, int Page, int TotalPages, int TotalResults, int? TotalMatches, string? Actor, string? Director,
    PersonChoice[] ActorChoices, PersonChoice[] DirectorChoices);

public record PersonChoice(int Id, string Name, int MovieCount, string[] KnownFor)
{
    public static PersonChoice From(Filmography person) => new(
        person.Id, person.Person, person.Movies.Count,
        [.. person.Movies.OrderByDescending(movie => movie.VoteCount).Take(3).Select(movie => movie.Title)]);
}

public static class MovieEndpoints
{
    public static void MapMovies(this WebApplication app)
    {
        app.MapGet("/api/genres", () => Genres.All);

        var movies = app.MapGroup("/api/movies").RequireRateLimiting(RateLimits.Movies);
        movies.MapGet("/search", Search);
        movies.MapGet("/{id:int}", Details);
    }

    private static async Task<Results<Ok<SearchResponse>, ValidationProblem>> Search(
        [AsParameters] SearchRequest request, ClaimsPrincipal user, MovieSearch search, CancellationToken cancellation)
    {
        if (request.IsEmpty)
            return Invalid("Search", "Fill in at least one search field.");
        if (request.YearFrom > request.YearTo)
            return Invalid(nameof(request.YearTo), "The last year cannot be before the first year.");

        var people = await Task.WhenAll(
            search.FindPeopleAsync(request.Actor, request.ActorId, asDirector: false, request.IncludeAdult, cancellation),
            search.FindPeopleAsync(request.Director, request.DirectorId, asDirector: true, request.IncludeAdult, cancellation));
        var (actor, director) = (people[0].FirstOrDefault(), people[1].FirstOrDefault());
        if (actor is null && request.HasActor)
            return Invalid(nameof(request.Actor), $"No actor named \"{request.Actor ?? request.ActorId.ToString()}\" was found.");
        if (director is null && request.HasDirector)
            return Invalid(nameof(request.Director), $"No director named \"{request.Director ?? request.DirectorId.ToString()}\" was found.");

        var (actorChoices, directorChoices) = (ChoicesFrom(people[0]), ChoicesFrom(people[1]));
        if (actorChoices.Length > 0 || directorChoices.Length > 0)
            return TypedResults.Ok(new SearchResponse(
                [], Page: 1, TotalPages: 0, TotalResults: 0, TotalMatches: null, Actor: null, Director: null, actorChoices, directorChoices));

        var (movies, total) = await search.FindMoviesAsync(request, actor, director, user.Id(), cancellation);
        return TypedResults.Ok(new SearchResponse(
            [.. movies.Skip((request.Page - 1) * SearchRequest.PageSize).Take(SearchRequest.PageSize).Select(MovieSummary.From)],
            request.Page,
            TotalPages: (movies.Count + SearchRequest.PageSize - 1) / SearchRequest.PageSize,
            TotalResults: movies.Count,
            TotalMatches: total,
            actor?.Person,
            director?.Person,
            ActorChoices: [],
            DirectorChoices: []));

        static PersonChoice[] ChoicesFrom(IReadOnlyList<Filmography> found) =>
            found.Count > 1 ? [.. found.Select(PersonChoice.From)] : [];
    }

    private static async Task<Results<Ok<MovieDetails>, ProblemHttpResult>> Details(
        int id, string? actor, ClaimsPrincipal user, TmdbClient tmdb, InteractionService interactions, CancellationToken cancellation) =>
        await tmdb.GetDetailsAsync(id, cancellation) is { } movie
            ? TypedResults.Ok(MovieDetails.From(movie, actor, await interactions.GetTypesAsync(user.Id(), id, cancellation)))
            : UnknownMovie();

    public static ProblemHttpResult UnknownMovie() =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, detail: "This movie does not exist.");

    private static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
