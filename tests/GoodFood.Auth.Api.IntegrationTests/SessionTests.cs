using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using GoodFood.Auth.Api.Contracts;
using GoodFood.Auth.Api.Data;
using GoodFood.Auth.Api.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace GoodFood.Auth.Api.IntegrationTests;

public sealed class SessionTests(
    CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task Login_returns_signed_tokens_with_user_claims()
    {
        using var client = factory.CreateClient();
        var email = UniqueEmail("login");
        const string password = "ValidPassword123";
        await RegisterAsync(client, email, password);

        var response = await LoginAsync(client, email, password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tokens = await response.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(tokens);
        Assert.Equal("Bearer", tokens.TokenType);
        Assert.False(string.IsNullOrWhiteSpace(tokens.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(tokens.RefreshToken));
        Assert.Equal(
            factory.Clock.GetUtcNow().AddMinutes(15),
            tokens.AccessTokenExpiresAtUtc);
        Assert.Equal(
            factory.Clock.GetUtcNow().AddDays(7),
            tokens.RefreshTokenExpiresAtUtc);

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(tokens.AccessToken);
        Assert.Equal("GoodFood.Auth", jwt.Issuer);
        Assert.Contains("GoodFood.Services", jwt.Audiences);
        Assert.Equal(email, jwt.Claims.Single(claim => claim.Type == "email").Value);
        Assert.Equal("Jean", jwt.Claims.Single(claim => claim.Type == "given_name").Value);
        Assert.Equal("Dupont", jwt.Claims.Single(claim => claim.Type == "family_name").Value);
        Assert.Equal(AppRoles.Client, jwt.Claims.Single(claim => claim.Type == "role").Value);
        Assert.False(string.IsNullOrWhiteSpace(
            jwt.Claims.Single(claim => claim.Type == "sub").Value));
        Assert.False(string.IsNullOrWhiteSpace(
            jwt.Claims.Single(claim => claim.Type == "jti").Value));

        var jwtOptions = factory.Services
            .GetRequiredService<IOptions<JwtOptions>>()
            .Value;
        var principal = new JwtSecurityTokenHandler().ValidateToken(
            tokens.AccessToken,
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtOptions.Issuer,
                ValidateAudience = true,
                ValidAudience = jwtOptions.Audience,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
                ClockSkew = TimeSpan.Zero
            },
            out _);
        Assert.NotNull(principal);

        await using var scope = factory.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var session = await dbContext.RefreshSessions.SingleAsync(
            value => value.TokenHash
                == TokenService.HashRefreshToken(tokens.RefreshToken));
        Assert.NotEqual(tokens.RefreshToken, session.TokenHash);
        Assert.Null(session.RevokedAtUtc);
    }

    [Fact]
    public async Task Login_returns_the_same_error_for_unknown_user_and_wrong_password()
    {
        using var client = factory.CreateClient();
        var email = UniqueEmail("invalid-login");
        await RegisterAsync(client, email, "ValidPassword123");

        var wrongPassword = await LoginAsync(
            client,
            email,
            "WrongPassword123");
        var unknownUser = await LoginAsync(
            client,
            UniqueEmail("unknown"),
            "WrongPassword123");

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownUser.StatusCode);

        var firstProblem = await wrongPassword.Content
            .ReadFromJsonAsync<ProblemDetails>();
        var secondProblem = await unknownUser.Content
            .ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(firstProblem);
        Assert.NotNull(secondProblem);
        Assert.Equal(firstProblem.Title, secondProblem.Title);
        Assert.Equal(firstProblem.Detail, secondProblem.Detail);
    }

    [Fact]
    public async Task Refresh_rotates_the_token_and_rejects_replay()
    {
        using var client = factory.CreateClient();
        var email = UniqueEmail("refresh");
        const string password = "ValidPassword123";
        await RegisterAsync(client, email, password);
        var loginResponse = await LoginAsync(client, email, password);
        var initialTokens = await loginResponse.Content
            .ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(initialTokens);

        var refreshResponse = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = initialTokens.RefreshToken });

        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);
        var rotatedTokens = await refreshResponse.Content
            .ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(rotatedTokens);
        Assert.NotEqual(initialTokens.RefreshToken, rotatedTokens.RefreshToken);

        var replayResponse = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = initialTokens.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, replayResponse.StatusCode);

        var activeResponse = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = rotatedTokens.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, activeResponse.StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_the_current_session()
    {
        using var client = factory.CreateClient();
        var email = UniqueEmail("logout");
        const string password = "ValidPassword123";
        await RegisterAsync(client, email, password);
        var firstLogin = await LoginAsync(client, email, password);
        var secondLogin = await LoginAsync(client, email, password);
        var firstSession = await firstLogin.Content.ReadFromJsonAsync<TokenResponse>();
        var secondSession = await secondLogin.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(firstSession);
        Assert.NotNull(secondSession);

        var logoutResponse = await client.PostAsJsonAsync(
            "/api/auth/logout",
            new LogoutRequest { RefreshToken = firstSession.RefreshToken });
        var revokedRefresh = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = firstSession.RefreshToken });
        var activeRefresh = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = secondSession.RefreshToken });

        Assert.Equal(HttpStatusCode.NoContent, logoutResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, revokedRefresh.StatusCode);
        Assert.Equal(HttpStatusCode.OK, activeRefresh.StatusCode);
    }

    [Fact]
    public async Task Logout_and_refresh_reject_an_unknown_token()
    {
        using var client = factory.CreateClient();
        var unknown = "jeton-inconnu-" + Guid.NewGuid().ToString("N");

        var logout = await client.PostAsJsonAsync(
            "/api/auth/logout",
            new LogoutRequest { RefreshToken = unknown });
        var refresh = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = unknown });

        Assert.Equal(HttpStatusCode.Unauthorized, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task Logout_twice_rejects_the_second_call()
    {
        using var client = factory.CreateClient();
        var email = UniqueEmail("logout-twice");
        const string password = "ValidPassword123";
        await RegisterAsync(client, email, password);
        var login = await LoginAsync(client, email, password);
        var tokens = await login.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(tokens);
        var request = new LogoutRequest { RefreshToken = tokens.RefreshToken };

        var first = await client.PostAsJsonAsync("/api/auth/logout", request);
        var second = await client.PostAsJsonAsync("/api/auth/logout", request);

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
    }

    [Fact]
    public async Task Refresh_rejects_an_expired_session()
    {
        using var client = factory.CreateClient();
        var email = UniqueEmail("expired");
        const string password = "ValidPassword123";
        await RegisterAsync(client, email, password);
        var loginResponse = await LoginAsync(client, email, password);
        var tokens = await loginResponse.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(tokens);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
            var tokenHash = TokenService.HashRefreshToken(tokens.RefreshToken);
            var session = await dbContext.RefreshSessions.SingleAsync(
                value => value.TokenHash == tokenHash);
            session.ExpiresAtUtc = factory.Clock.GetUtcNow().AddSeconds(-1);
            await dbContext.SaveChangesAsync();
        }

        var response = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = tokens.RefreshToken });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task RegisterAsync(
        HttpClient client,
        string email,
        string password)
    {
        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest
            {
                Email = email,
                Password = password,
                FirstName = "Jean",
                LastName = "Dupont"
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static Task<HttpResponseMessage> LoginAsync(
        HttpClient client,
        string email,
        string password) => client.PostAsJsonAsync(
        "/api/auth/login",
        new LoginRequest { Email = email, Password = password });

    private static string UniqueEmail(string prefix) =>
        $"{prefix}.{Guid.NewGuid():N}@example.com";
}
