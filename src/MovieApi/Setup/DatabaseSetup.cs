using Microsoft.EntityFrameworkCore;
using MovieApi.Data;
using MovieApi.Services;

namespace MovieApi.Setup;

public static class DatabaseSetup
{
    public static async Task PrepareDatabaseAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();

        await scope.ServiceProvider.GetRequiredService<UserService>().RegisterAsync(
            app.Configuration.Required("DemoUser:UserName"),
            app.Configuration.Required("DemoUser:Password"));
    }
}
