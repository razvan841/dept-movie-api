using Microsoft.EntityFrameworkCore;
using MovieApi.Auth;

namespace MovieApi.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    protected override void OnModelCreating(ModelBuilder builder) =>
        builder.Entity<User>(user =>
        {
            user.Property(u => u.UserName).HasMaxLength(Credentials.MaxUserNameLength);
            user.HasIndex(u => u.UserName).IsUnique();
        });
}
