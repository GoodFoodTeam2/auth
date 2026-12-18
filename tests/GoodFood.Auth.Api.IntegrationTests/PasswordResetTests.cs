using System.Net;
using System.Net.Http.Json;
using System.Text;
using GoodFood.Auth.Api.Contracts;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoodFood.Auth.Api.IntegrationTests;

public sealed class PasswordResetTests(
    CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task Forgot_password_returns_accepted_without_exposing_the_account()
    {
        using var client = factory.CreateClient();
        var existingEmail = UniqueEmail("forgot-existing");
        var unknownEmail = UniqueEmail("forgot-unknown");
        await RegisterAsync(client, existingEmail, "ValidPassword123");

        var existingResponse = await client.PostAsJsonAsync(
            "/api/auth/forgot-password",
            new ForgotPasswordRequest { Email = existingEmail });
        var unknownResponse = await client.PostAsJsonAsync(
            "/api/auth/forgot-password",
            new ForgotPasswordRequest { Email = unknownEmail });

        Assert.Equal(HttpStatusCode.Accepted, existingResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, unknownResponse.StatusCode);
        Assert.Contains(
            factory.EmailSender.Messages,
            message => message.Email == existingEmail);
        Assert.DoesNotContain(
            factory.EmailSender.Messages,
            message => message.Email == unknownEmail);
    }

    [Fact]
    public async Task Reset_password_changes_the_password_and_revokes_sessions()
    {
        using var client = factory.CreateClient();
        var email = UniqueEmail("reset");
        const string oldPassword = "OldPassword123";
        const string newPassword = "NewPassword456";
        await RegisterAsync(client, email, oldPassword);
        var firstLogin = await LoginAsync(client, email, oldPassword);
        var secondLogin = await LoginAsync(client, email, oldPassword);
        var firstSession = await firstLogin.Content.ReadFromJsonAsync<TokenResponse>();
        var secondSession = await secondLogin.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(firstSession);
        Assert.NotNull(secondSession);

        await client.PostAsJsonAsync(
            "/api/auth/forgot-password",
            new ForgotPasswordRequest { Email = email });
        var resetEmail = factory.EmailSender.Messages.Single(
            message => message.Email == email);
        var encodedToken = WebEncoders.Base64UrlEncode(
            Encoding.UTF8.GetBytes(resetEmail.Token));

        var resetResponse = await client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new ResetPasswordRequest
            {
                Email = email,
                Token = encodedToken,
                NewPassword = newPassword
            });

        Assert.Equal(HttpStatusCode.NoContent, resetResponse.StatusCode);

        var oldLogin = await LoginAsync(client, email, oldPassword);
        var newLogin = await LoginAsync(client, email, newPassword);
        var firstRefresh = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = firstSession.RefreshToken });
        var secondRefresh = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest { RefreshToken = secondSession.RefreshToken });

        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, firstRefresh.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, secondRefresh.StatusCode);
    }

    [Fact]
    public async Task Reset_password_rejects_an_invalid_token()
    {
        using var client = factory.CreateClient();
        var email = UniqueEmail("invalid-reset");
        await RegisterAsync(client, email, "ValidPassword123");

        var response = await client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new ResetPasswordRequest
            {
                Email = email,
                Token = WebEncoders.Base64UrlEncode(
                    Encoding.UTF8.GetBytes("invalid-token")),
                NewPassword = "NewPassword456"
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Reset_password_rejects_an_unknown_account()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new ResetPasswordRequest
            {
                Email = UniqueEmail("unknown-reset"),
                Token = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes("any-token")),
                NewPassword = "NewPassword456"
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Token", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Reset_password_rejects_a_token_that_is_not_base64()
    {
        using var client = factory.CreateClient();
        var email = UniqueEmail("malformed-reset");
        await RegisterAsync(client, email, "ValidPassword123");

        var response = await client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new ResetPasswordRequest
            {
                Email = email,
                Token = "!!! pas un jeton !!!",
                NewPassword = "NewPassword456"
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Reset_password_rejects_a_weak_password_and_keeps_the_old_one()
    {
        using var client = factory.CreateClient();
        var email = UniqueEmail("weak-reset");
        const string password = "ValidPassword123";
        await RegisterAsync(client, email, password);
        await client.PostAsJsonAsync(
            "/api/auth/forgot-password",
            new ForgotPasswordRequest { Email = email });
        var resetEmail = factory.EmailSender.Messages.Single(
            message => message.Email == email);

        var response = await client.PostAsJsonAsync(
            "/api/auth/reset-password",
            new ResetPasswordRequest
            {
                Email = email,
                Token = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(resetEmail.Token)),
                NewPassword = "court"
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("NewPassword", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, email, password)).StatusCode);
    }

    [Fact]
    public async Task Reset_token_cannot_be_used_twice()
    {
        using var client = factory.CreateClient();
        var email = UniqueEmail("replay-reset");
        await RegisterAsync(client, email, "ValidPassword123");
        await client.PostAsJsonAsync(
            "/api/auth/forgot-password",
            new ForgotPasswordRequest { Email = email });
        var token = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(
            factory.EmailSender.Messages.Single(message => message.Email == email).Token));
        var request = new ResetPasswordRequest
        {
            Email = email,
            Token = token,
            NewPassword = "NewPassword456"
        };

        var first = await client.PostAsJsonAsync("/api/auth/reset-password", request);
        var replay = await client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest { Email = email, Token = token, NewPassword = "OtherPassword789" });

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, email, "NewPassword456")).StatusCode);
    }

    [Fact]
    public void Reset_tokens_are_limited_to_thirty_minutes()
    {
        var options = factory.Services
            .GetRequiredService<IOptions<DataProtectionTokenProviderOptions>>()
            .Value;

        Assert.Equal(TimeSpan.FromMinutes(30), options.TokenLifespan);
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
