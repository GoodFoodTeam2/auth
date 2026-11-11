using GoodFood.Auth.Api.Security;

namespace GoodFood.Auth.Api.Contracts;

public sealed record TokenResponse(
    string TokenType,
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAtUtc)
{
    public static TokenResponse FromSession(SessionTokens session) => new(
        "Bearer",
        session.AccessToken,
        session.AccessTokenExpiresAtUtc,
        session.RefreshToken,
        session.RefreshTokenExpiresAtUtc);
}
