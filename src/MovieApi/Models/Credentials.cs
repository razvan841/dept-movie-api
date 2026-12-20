using System.ComponentModel.DataAnnotations;

namespace MovieApi.Models;

public record Credentials(
    [Required(ErrorMessage = "Username is required.")]
    [StringLength(Credentials.MaxUserNameLength, MinimumLength = 3, ErrorMessage = "Username must be {2} to {1} characters long.")]
    [RegularExpression("^[a-zA-Z0-9._-]+$", ErrorMessage = "Username can only contain letters, digits, '.', '_' and '-'.")]
    string UserName,
    [Required(ErrorMessage = "Password is required.")]
    [StringLength(128, MinimumLength = 8, ErrorMessage = "Password must be {2} to {1} characters long.")]
    [RegularExpression(@"(?s)(?=.*[0-9])(?=.*\p{Lu}).*", ErrorMessage = "Password must contain at least one digit and one uppercase letter.")]
    string Password)
{
    public const int MaxUserNameLength = 32;
}
