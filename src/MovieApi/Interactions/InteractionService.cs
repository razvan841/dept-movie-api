using Microsoft.EntityFrameworkCore;
using MovieApi.Data;

namespace MovieApi.Interactions;

public class InteractionService(AppDbContext db)
{
    public Task<string[]> GetTypesAsync(Guid userId, int movieId, CancellationToken cancellation) =>
        OfMovie(userId, movieId).Select(i => i.Type).Order().ToArrayAsync(cancellation);

    public Task<Interaction[]> GetAllAsync(Guid userId, CancellationToken cancellation) =>
        db.Interactions.AsNoTracking().Where(i => i.UserId == userId).ToArrayAsync(cancellation);

    // Returns false when the user no longer exists.
    public async Task<bool> AddAsync(Guid userId, int movieId, string type, CancellationToken cancellation)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        // Locks the user until the end of the transaction. Otherwise a like and a dislike at the same time could both be stored.
        var user = await db.Users
            .FromSql($"""SELECT * FROM "Users" WHERE "Id" = {userId} FOR UPDATE""")
            .SingleOrDefaultAsync(cancellation);
        if (user is null)
            return false;

        var opposites = OppositesOf(type);
        await OfMovie(userId, movieId).Where(i => opposites.Contains(i.Type)).ExecuteDeleteAsync(cancellation);
        if (!await OfMovie(userId, movieId).AnyAsync(i => i.Type == type, cancellation))
        {
            db.Interactions.Add(new Interaction { UserId = userId, MovieId = movieId, Type = type, CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync(cancellation);
        }

        await transaction.CommitAsync(cancellation);
        return true;
    }

    public Task RemoveAsync(Guid userId, int movieId, string type, CancellationToken cancellation) =>
        OfMovie(userId, movieId).Where(i => i.Type == type).ExecuteDeleteAsync(cancellation);

    // The movies that were added last come first.
    public async Task<(int[] MovieIds, int Total)> ListAsync(
        Guid userId, string type, int page, int pageSize, CancellationToken cancellation)
    {
        var all = db.Interactions.Where(i => i.UserId == userId && i.Type == type);
        var movieIds = await all
            .OrderByDescending(i => i.CreatedAt).ThenBy(i => i.MovieId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(i => i.MovieId)
            .ToArrayAsync(cancellation);
        return (movieIds, await all.CountAsync(cancellation));
    }

    private IQueryable<Interaction> OfMovie(Guid userId, int movieId) =>
        db.Interactions.Where(i => i.UserId == userId && i.MovieId == movieId);

    private static string[] OppositesOf(string type) => type switch
    {
        Interaction.Dislike => [Interaction.Like, Interaction.Favorite],
        Interaction.Like or Interaction.Favorite => [Interaction.Dislike],
        _ => []
    };
}
