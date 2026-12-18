using System.ComponentModel.DataAnnotations;

namespace GoodFood.Auth.Api.Contracts;

public sealed record ClientProfile(Guid Id, string Email, string FirstName, string LastName);

public sealed class UpdateClientProfileRequest
{
    [Required(ErrorMessage = "Le prénom est obligatoire.")]
    [StringLength(100, ErrorMessage = "Le prénom est limité à 100 caractères.")]
    public string FirstName { get; init; } = string.Empty;

    [Required(ErrorMessage = "Le nom est obligatoire.")]
    [StringLength(100, ErrorMessage = "Le nom est limité à 100 caractères.")]
    public string LastName { get; init; } = string.Empty;
}

public sealed class ChangeClientPasswordRequest
{
    [Required(ErrorMessage = "L’ancien mot de passe est obligatoire.")]
    [StringLength(128, ErrorMessage = "L’ancien mot de passe est limité à 128 caractères.")]
    public string CurrentPassword { get; init; } = string.Empty;

    [Required(ErrorMessage = "Le nouveau mot de passe est obligatoire.")]
    [StringLength(128, MinimumLength = 12,
        ErrorMessage = "Le nouveau mot de passe doit contenir entre 12 et 128 caractères.")]
    public string NewPassword { get; init; } = string.Empty;
}
