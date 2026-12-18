using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MovieApi;
using MovieApi.Auth;
using MovieApi.Data;

var builder = WebApplication.CreateBuilder(args);

var postgres = builder.Configuration.Required("ConnectionStrings:Postgres");
var redis = builder.Configuration.Required("ConnectionStrings:Redis");

builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(postgres));
builder.Services.AddProblemDetails();
builder.Services.AddValidation();
builder.AddAuth();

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

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapAuth();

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
