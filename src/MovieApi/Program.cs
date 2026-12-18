using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

var postgres = RequiredConnectionString("Postgres");
var redis = RequiredConnectionString("Redis");

// Postgres holds the users, so the app cannot work without it.
// Redis is only a cache: losing it makes the app slower, not broken.
builder.Services.AddHealthChecks()
    .AddNpgSql(postgres, name: "postgres", failureStatus: HealthStatus.Unhealthy, timeout: TimeSpan.FromSeconds(3))
    .AddRedis(redis, name: "redis", failureStatus: HealthStatus.Degraded, timeout: TimeSpan.FromSeconds(3));

var app = builder.Build();

// Only status names are returned. Exception details could reveal hosts or credentials.
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = (context, report) => context.Response.WriteAsJsonAsync(new
    {
        status = report.Status.ToString(),
        checks = report.Entries.ToDictionary(entry => entry.Key, entry => entry.Value.Status.ToString())
    })
});

app.Run();

string RequiredConnectionString(string name)
{
    var value = builder.Configuration.GetConnectionString(name);
    return string.IsNullOrWhiteSpace(value)
        ? throw new InvalidOperationException($"Connection string '{name}' is missing. See the README for setup.")
        : value;
}
