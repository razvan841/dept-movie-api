using System.Numerics.Tensors;
using MovieApi.Data;
using MovieApi.Interactions;
using MovieApi.Movies;

namespace MovieApi.Recommendations;

public class Recommender(InteractionService interactions, TmdbClient tmdb, MovieEncoder encoder)
{
    // With feedback on this many movies, the user's taste and the reviews count equally.
    private const double EnoughFeedback = 5;
    // The reviews always keep the other 20%.
    private const double MaxTasteWeight = 0.8;

    // With this many reviews, a movie's own rating and the default rating count equally.
    private const double EnoughReviews = 100;
    // A bit below the usual 6.7 on TMDB, so an unknown movie does not beat a decent one.
    private const double DefaultRating = 6;

    public async Task<IReadOnlyList<TmdbMovie>> SortAsync(
        Guid userId, IReadOnlyList<TmdbMovie> movies, CancellationToken cancellation)
    {
        var feedback = (await interactions.GetAllAsync(userId, cancellation))
            .GroupBy(interaction => interaction.MovieId)
            .ToDictionary(movie => movie.Key, movie => movie.Sum(interaction => WeightOf(interaction.Type)));
        var known = await tmdb.GetDetailsAsync(feedback.Keys, cancellation);
        if (known.Count == 0)
            return [.. movies.OrderByDescending(ReviewScore)];

        var encoded = await encoder.EncodeAsync(
            movies.Select(MovieSummary.From).UnionBy(known.Select(MovieSummary.From), movie => movie.Id), cancellation);

        // The user's taste is the sum of the movies they gave feedback on. A dislike is subtracted.
        var taste = new float[encoded.Values.First().Length];
        foreach (var movie in known)
            TensorPrimitives.MultiplyAdd(encoded[movie.Id], feedback[movie.Id], taste, taste);

        var tasteWeight = Math.Min(MaxTasteWeight, known.Count / (known.Count + EnoughFeedback));
        return [.. movies.OrderByDescending(movie =>
            tasteWeight * TensorPrimitives.CosineSimilarity(taste, encoded[movie.Id]) + (1 - tasteWeight) * ReviewScore(movie))];
    }

    // From 0 to 1. With few reviews, the rating stays close to the default: a 10 from 2 people counts as a 6.1.
    private static double ReviewScore(TmdbMovie movie) =>
        (movie.VoteCount * movie.VoteAverage + EnoughReviews * DefaultRating) / (movie.VoteCount + EnoughReviews) / 10;

    private static float WeightOf(string type) => type switch
    {
        Interaction.Favorite => 1,
        Interaction.Like => 0.6f,
        Interaction.Watchlist => 0.3f,
        _ => -0.5f
    };
}
