namespace MovieApi.Setup;

public static class ConfigurationExtensions
{
    /// <summary>Reads a setting the app cannot run without, so a missing one stops startup instead of failing later.</summary>
    public static string Required(this IConfiguration configuration, string key)
    {
        var value = configuration[key];
        return string.IsNullOrWhiteSpace(value)
            ? throw new InvalidOperationException($"Setting '{key}' is missing. See the README for setup.")
            : value;
    }
}
