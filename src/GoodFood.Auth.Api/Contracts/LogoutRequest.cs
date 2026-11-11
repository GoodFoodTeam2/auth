using System.ComponentModel.DataAnnotations;

namespace GoodFood.Auth.Api.Contracts;

public sealed class LogoutRequest
{
    [Required]
    [StringLength(200)]
    public string RefreshToken { get; init; } = string.Empty;
}
