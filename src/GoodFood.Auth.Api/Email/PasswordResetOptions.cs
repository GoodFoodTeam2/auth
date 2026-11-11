namespace GoodFood.Auth.Api.Email;

public sealed class PasswordResetOptions
{
    public const string SectionName = "PasswordReset";

    public required string FrontendUrl { get; init; }

    public int TokenLifetimeMinutes { get; init; }
}
