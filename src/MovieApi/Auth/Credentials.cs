using System.ComponentModel.DataAnnotations;

namespace MovieApi.Auth;

public record Credentials(
    [Required, StringLength(Credentials.MaxUserNameLength, MinimumLength = 3), RegularExpression("^[a-zA-Z0-9._-]+$", ErrorMessage = "Use only letters, digits, '.', '_' and '-'.")]
    string UserName,
    [Required, StringLength(128, MinimumLength = Credentials.MinPasswordLength)]
    string Password)
{
    public const int MaxUserNameLength = 32;
    public const int MinPasswordLength = 6;
}
