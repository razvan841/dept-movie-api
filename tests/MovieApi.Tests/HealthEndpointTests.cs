using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MovieApi.Tests;

public class HealthEndpointTests
{
    // Nothing listens on port 1, so both dependencies are unreachable.
    private const string UnreachablePostgres = "Host=127.0.0.1;Port=1;Username=u;Password=super-secret;Timeout=1";
    private const string UnreachableRedis = "127.0.0.1:1,abortConnect=false,connectTimeout=500,asyncTimeout=500,syncTimeout=500";

    [Fact]
    public async Task Postgres_outage_is_unhealthy_but_redis_outage_is_only_degraded()
    {
        await using var factory = CreateFactory(UnreachablePostgres, UnreachableRedis);

        var response = await factory.CreateClient().GetAsync("/health");
        var body = await response.Content.ReadFromJsonAsync<HealthResponse>();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", body!.Status);
        Assert.Equal("Unhealthy", body.Checks["postgres"]);
        Assert.Equal("Degraded", body.Checks["redis"]);
    }

    [Fact]
    public async Task Failure_response_does_not_leak_connection_details()
    {
        await using var factory = CreateFactory(UnreachablePostgres, UnreachableRedis);

        var body = await factory.CreateClient().GetStringAsyncIgnoringStatus("/health");

        Assert.DoesNotContain("super-secret", body);
        Assert.DoesNotContain("127.0.0.1", body);
    }

    [Fact]
    public void Missing_connection_string_stops_startup_with_a_clear_message()
    {
        using var factory = CreateFactory(postgres: "", UnreachableRedis);

        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Contains("'Postgres' is missing", error.Message);
    }

    private static WebApplicationFactory<Program> CreateFactory(string postgres, string redis) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            host.UseSetting("ConnectionStrings:Postgres", postgres);
            host.UseSetting("ConnectionStrings:Redis", redis);
        });

    private record HealthResponse(string Status, Dictionary<string, string> Checks);
}

internal static class HttpClientExtensions
{
    public static async Task<string> GetStringAsyncIgnoringStatus(this HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        return await response.Content.ReadAsStringAsync();
    }
}
