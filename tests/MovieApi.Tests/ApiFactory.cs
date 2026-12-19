using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MovieApi.Movies;
using Testcontainers.PostgreSql;

namespace MovieApi.Tests;

/// <summary>Runs the real app in memory, with test settings.</summary>
public class ApiFactory(string postgres, params (string Key, string Value)[] settings) : WebApplicationFactory<Program>
{
    public const string SigningKey = "signing-key-used-only-by-the-tests-0123456789";
    public const string TmdbToken = "tmdb-token-used-only-by-the-tests";

    public FakeTmdb Tmdb { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder host)
    {
        // The same mode as in Docker. Development mode handles some errors differently.
        host.UseEnvironment("Production");
        host.UseSetting("ConnectionStrings:Postgres", postgres);
        // Nothing listens on port 1, so Redis is always unreachable here.
        host.UseSetting("ConnectionStrings:Redis", "127.0.0.1:1,abortConnect=false,connectTimeout=500,asyncTimeout=500,syncTimeout=500");
        host.UseSetting("Jwt:SigningKey", SigningKey);
        host.UseSetting("Tmdb:AccessToken", TmdbToken);
        host.UseSetting("RateLimits:AuthPerMinute", "100000");
        host.ConfigureTestServices(services =>
            services.AddHttpClient<TmdbClient>().ConfigurePrimaryHttpMessageHandler(() => Tmdb));
        foreach (var (key, value) in settings)
        {
            host.UseSetting(key, value);
        }
    }
}

/// <summary>One real PostgreSQL in Docker, shared by the tests in the "api" collection.</summary>
public class ApiFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();

    public ApiFactory Api { get; private set; } = null!;

    public ApiFactory CreateApi(params (string Key, string Value)[] settings) => new(_postgres.GetConnectionString(), settings);

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        Api = CreateApi();
    }

    public async Task DisposeAsync()
    {
        await Api.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}

[CollectionDefinition("api")]
public class ApiCollection : ICollectionFixture<ApiFixture>;
