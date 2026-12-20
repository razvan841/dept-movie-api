using System.ComponentModel.DataAnnotations;
using MovieApi.Data;

namespace MovieApi.Models;

public class InteractionTypeAttribute : AllowedValuesAttribute
{
    public InteractionTypeAttribute() : base(Interaction.Like, Interaction.Dislike, Interaction.Watchlist, Interaction.Favorite) =>
        ErrorMessage = "Choose like, dislike, watchlist or favorite.";
}
