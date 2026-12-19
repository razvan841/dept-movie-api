using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MovieApi;
using MovieApi.Auth;
using MovieApi.Data;
using MovieApi.Interactions;
using MovieApi.Movies;
using MovieApi.Recommendations;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, WebRootPath = "frontend" });

var postgres = builder.Configuration.Required("ConnectionStrings:Postgres");
var redis = builder.Configuration.Required("ConnectionStrings:Redis");

builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(postgres));
builder.Services.AddValidation();
builder.AddErrorHandling();
builder.AddRateLimits();
builder.AddAuth();
builder.AddMovies();
builder.Services.AddScoped<InteractionService>();
builder.Services.AddScoped<Recommender>();
builder.Services.AddSingleton<MovieEncoder>();

// Postgres holds the users, so the app cannot work without it.
// Redis is only a cache: losing it makes the app slower, not broken.
builder.Services.AddHealthChecks()
    .AddNpgSql(postgres, name: "postgres", failureStatus: HealthStatus.Unhealthy, timeout: TimeSpan.FromSeconds(3))
    .AddRedis(redis, name: "redis", failureStatus: HealthStatus.Degraded, timeout: TimeSpan.FromSeconds(3));

var app = builder.Build();

await app.PrepareDatabaseAsync();

// Together these give every error the same JSON shape (ProblemDetails), without internal details.
app.UseExceptionHandler();
app.UseStatusCodePages();

// The page is public, because it contains the login form. The movie data behind it is not.
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    // Browsers may keep these files, but must ask if they changed. Otherwise an update can mix old and new files.
    OnPrepareResponse = file => file.Context.Response.Headers.CacheControl = "no-cache"
});

app.UseAuthentication();
app.UseAuthorization();
// Comes after the login check, because movie requests are counted per user.
app.UseRateLimiter();

app.MapAuth();
app.MapMovies();
app.MapInteractions();

// Only status names are returned. Exception details could reveal hosts or credentials.
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = (context, report) => context.Response.WriteAsJsonAsync(new
    {
        status = report.Status.ToString(),
        checks = report.Entries.ToDictionary(entry => entry.Key, entry => entry.Value.Status.ToString())
    })
}).AllowAnonymous();

app.Run();
