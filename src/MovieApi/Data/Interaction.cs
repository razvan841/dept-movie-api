namespace MovieApi.Data;

public class Interaction
{
    public const string Like = "like";
    public const string Dislike = "dislike";
    public const string Watchlist = "watchlist";
    public const string Favorite = "favorite";

    public Guid UserId { get; set; }

    public int MovieId { get; set; }

    public required string Type { get; set; }

    public DateTime CreatedAt { get; set; }
}
