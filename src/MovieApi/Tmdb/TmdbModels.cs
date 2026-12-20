namespace MovieApi.Tmdb;

public record TmdbMatches(IReadOnlyList<TmdbMovie> Movies, int? Total);

public record TmdbPage<T>(T[] Results, int TotalPages, int TotalResults);

public record TmdbMovie(
    int Id, string Title, string? Overview, string? ReleaseDate, string? PosterPath,
    int[] GenreIds, double VoteAverage, int VoteCount, bool Adult, string? Job);

public record TmdbPerson(int Id, string Name);

public record TmdbPersonCredits(TmdbMovie[] Cast, TmdbMovie[] Crew);

public record TmdbPersonDetails(int Id, string Name, TmdbPersonCredits MovieCredits);

public record TmdbDetails(
    int Id, string Title, string? Tagline, string? Overview, string? ReleaseDate, int? Runtime, string? PosterPath,
    Genre[] Genres, double VoteAverage, int VoteCount, TmdbMovieCredits Credits);

public record TmdbMovieCredits(TmdbCredit[] Cast, TmdbCredit[] Crew);

public record TmdbCredit(int Id, string Name, string? Job);
