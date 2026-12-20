namespace MovieApi.Models;

// The choices are only filled in when several people have the name, so the user has to pick one first. There are no results then.
public record SearchResponse(
    MovieSummary[] Results, int Page, int TotalPages, int TotalResults, int? TotalMatches, string? Actor, string? Director,
    PersonChoice[] ActorChoices, PersonChoice[] DirectorChoices);

public record PersonChoice(int Id, string Name, int MovieCount, string[] KnownFor)
{
    public static PersonChoice From(Filmography person) => new(
        person.Id, person.Person, person.Movies.Count,
        [.. person.Movies.OrderByDescending(movie => movie.VoteCount).Take(3).Select(movie => movie.Title)]);
}
