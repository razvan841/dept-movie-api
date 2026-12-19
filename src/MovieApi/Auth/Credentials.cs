using System.ComponentModel.DataAnnotations;

namespace MovieApi.Auth;

public record Credentials(
    [Required(ErrorMessage = "Username is required.")]
    [StringLength(Credentials.MaxUserNameLength, MinimumLength = 3, ErrorMessage = "Username must be {2} to {1} characters long.")]
    [RegularExpression("^[a-zA-Z0-9._-]+$", ErrorMessage = "Username can only contain letters, digits, '.', '_' and '-'.")]
    string UserName,
    [Required(ErrorMessage = "Password is required.")]
    [StringLength(128, MinimumLength = Credentials.MinPasswordLength, ErrorMessage = "Password must be {2} to {1} characters long.")]
    string Password)
{
    public const int MaxUserNameLength = 32;
    public const int MinPasswordLength = 6;
}
