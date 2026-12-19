using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using MovieApi.Auth;
using MovieApi.Data;
using MovieApi.Movies;

namespace MovieApi.Interactions;

public record MovieListResponse(MovieSummary[] Results, int Page, int TotalPages, int TotalResults);

public class InteractionTypeAttribute : AllowedValuesAttribute
{
    public InteractionTypeAttribute() : base(Interaction.Like, Interaction.Dislike, Interaction.Watchlist, Interaction.Favorite) =>
        ErrorMessage = "Choose like, dislike, watchlist or favorite.";
}

public static class InteractionEndpoints
{
    private const int PageSize = 20;

    public static void MapInteractions(this WebApplication app)
    {
        app.MapPut("/api/movies/{id:int}/{type}", Add).RequireRateLimiting(RateLimits.Movies);
        app.MapDelete("/api/movies/{id:int}/{type}", Remove).RequireRateLimiting(RateLimits.Movies);
        app.MapGet("/api/me/movies/{type}", List).RequireRateLimiting(RateLimits.Movies);
    }

    private static async Task<Results<Ok<string[]>, ProblemHttpResult, UnauthorizedHttpResult>> Add(
        int id, [InteractionType] string type, ClaimsPrincipal user,
        InteractionService interactions, TmdbClient tmdb, CancellationToken cancellation)
    {
        if (await tmdb.GetDetailsAsync(id, cancellation) is null)
            return MovieEndpoints.UnknownMovie();
        if (!await interactions.AddAsync(user.Id(), id, type, cancellation))
            return TypedResults.Unauthorized();

        return TypedResults.Ok(await interactions.GetTypesAsync(user.Id(), id, cancellation));
    }

    private static async Task<Ok<string[]>> Remove(
        int id, [InteractionType] string type, ClaimsPrincipal user,
        InteractionService interactions, CancellationToken cancellation)
    {
        await interactions.RemoveAsync(user.Id(), id, type, cancellation);
        return TypedResults.Ok(await interactions.GetTypesAsync(user.Id(), id, cancellation));
    }

    private static async Task<Ok<MovieListResponse>> List(
        [InteractionType] string type, ClaimsPrincipal user,
        InteractionService interactions, TmdbClient tmdb, CancellationToken cancellation,
        [Range(1, 10000, ErrorMessage = "Page must be between {1} and {2}.")] int page = 1)
    {
        var (movieIds, total) = await interactions.ListAsync(user.Id(), type, page, PageSize, cancellation);
        var movies = await Task.WhenAll(movieIds.Select(id => tmdb.GetDetailsAsync(id, cancellation)));
        return TypedResults.Ok(new MovieListResponse(
            // TMDB sometimes removes a movie.
            [.. movies.OfType<TmdbDetails>().Select(MovieSummary.From)],
            page,
            TotalPages: (total + PageSize - 1) / PageSize,
            TotalResults: total));
    }
}
