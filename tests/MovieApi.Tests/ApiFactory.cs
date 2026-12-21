using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using MovieApi.Data;
using MovieApi.Models;
using MovieApi.Services;
using MovieApi.Tmdb;
using Testcontainers.PostgreSql;

namespace MovieApi.Tests;

public class ApiFactory(string postgres, params (string Key, string Value)[] settings) : WebApplicationFactory<Program>
{
    public const string SigningKey = "0123456789012345678901234567890123456789";
    public const string TmdbToken = "fake-tmdb-token";

    public FakeTmdb Tmdb { get; } = new();

    public HttpClient CreateLoggedInClient()
    {
        var client = CreateClient();
        var user = new User { Id = Guid.NewGuid(), UserName = "tester" };
        client.DefaultRequestHeaders.Authorization = new("Bearer", Services.GetRequiredService<TokenService>().Create(user).AccessToken);
        return client;
    }

    public async Task<HttpClient> CreateRegisteredClientAsync()
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/auth/register", new { userName = $"user-{Guid.NewGuid():N}"[..20], password = "A-good-password1" });
        var token = await response.Content.ReadFromJsonAsync<TokenResponse>();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token!.AccessToken);
        return client;
    }

    public void ResetTmdb()
    {
        Tmdb.Reset();
        ((MemoryCache)Services.GetRequiredService<IMemoryCache>()).Clear();
    }

    protected override void ConfigureWebHost(IWebHostBuilder host)
    {
        host.UseEnvironment("Production");
        host.UseSetting("ConnectionStrings:Postgres", postgres);
        host.UseSetting("ConnectionStrings:Redis", "127.0.0.1:1,abortConnect=false,connectTimeout=500,asyncTimeout=500,syncTimeout=500");
        host.UseSetting("Jwt:SigningKey", SigningKey);
        host.UseSetting("Tmdb:AccessToken", TmdbToken);
        host.UseSetting("RateLimits:AuthPerMinute", "100000");
        host.UseSetting("RateLimits:MoviesPerMinute", "100000");
        host.ConfigureTestServices(services =>
            services.AddHttpClient<TmdbClient>().ConfigurePrimaryHttpMessageHandler(() => Tmdb));
        foreach (var (key, value) in settings)
        {
            host.UseSetting(key, value);
        }
    }
}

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
