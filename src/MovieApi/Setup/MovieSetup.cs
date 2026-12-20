using Microsoft.Extensions.Http.Resilience;
using MovieApi.Services;
using MovieApi.Tmdb;
using Polly;
using StackExchange.Redis;

namespace MovieApi.Setup;

public static class MovieSetup
{
    public static void AddMovies(this WebApplicationBuilder builder)
    {
        var redis = ConfigurationOptions.Parse(builder.Configuration.Required("ConnectionStrings:Redis"));
        // When Redis is down, continue without it at once instead of waiting for it to come back.
        redis.BacklogPolicy = BacklogPolicy.FailFast;
        builder.Services.AddStackExchangeRedisCache(options => options.ConfigurationOptions = redis);
        builder.Services.AddHybridCache(options => options.DefaultEntryOptions = new()
        {
            Expiration = TimeSpan.FromHours(1),
            LocalCacheExpiration = TimeSpan.FromMinutes(5)
        });

        var tmdbToken = builder.Configuration.Required("Tmdb:AccessToken");
        builder.Services
            .AddHttpClient<TmdbClient>(http =>
            {
                http.BaseAddress = new Uri("https://api.themoviedb.org/3/");
                http.DefaultRequestHeaders.Authorization = new("Bearer", tmdbToken);
                http.Timeout = TimeSpan.FromSeconds(10);
            })
            // Retries when TMDB is unreachable, too slow or too busy, but not when it rejects the request itself.
            .AddResilienceHandler("tmdb", pipeline => pipeline
                .AddRetry(new HttpRetryStrategyOptions { MaxRetryAttempts = 2, Delay = TimeSpan.FromMilliseconds(300) })
                .AddTimeout(TimeSpan.FromSeconds(3)));

        builder.Services.AddScoped<MovieSearch>();
    }
}
