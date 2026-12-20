namespace MovieApi.Models;

public record TokenResponse(string AccessToken, DateTimeOffset ExpiresAt);
