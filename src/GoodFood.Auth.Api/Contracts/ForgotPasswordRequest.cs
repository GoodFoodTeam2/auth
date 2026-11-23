using System.ComponentModel.DataAnnotations;

namespace GoodFood.Auth.Api.Contracts;

public sealed class ForgotPasswordRequest
{
    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string Email { get; init; } = string.Empty;
}
