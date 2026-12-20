using MovieApi.Tmdb;

namespace MovieApi.Models;

public record Filmography(int Id, string Person, IReadOnlyList<TmdbMovie> Movies)
{
    public bool Includes(TmdbMovie movie) => Movies.Any(other => other.Id == movie.Id);
}
