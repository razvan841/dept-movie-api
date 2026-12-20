namespace MovieApi.Models;

public record MovieListResponse(MovieSummary[] Results, int Page, int TotalPages, int TotalResults);
