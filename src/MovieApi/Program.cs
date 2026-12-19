using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MovieApi;
using MovieApi.Auth;
using MovieApi.Data;
using MovieApi.Movies;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, WebRootPath = "frontend" });

var postgres = builder.Configuration.Required("ConnectionStrings:Postgres");
var redis = builder.Configuration.Required("ConnectionStrings:Redis");
var tmdbToken = builder.Configuration.Required("Tmdb:AccessToken");

builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(postgres));
builder.Services.AddProblemDetails();
builder.Services.AddValidation();
builder.AddAuth();
builder.Services.AddScoped<MovieSearch>();
builder.Services.AddHttpClient<TmdbClient>(http =>
{
    http.BaseAddress = new Uri("https://api.themoviedb.org/3/");
    http.DefaultRequestHeaders.Authorization = new("Bearer", tmdbToken);
});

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

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapAuth();
app.MapMovies();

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
