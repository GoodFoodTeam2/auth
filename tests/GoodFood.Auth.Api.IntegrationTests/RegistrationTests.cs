using System.Net;
using System.Net.Http.Json;
using GoodFood.Auth.Api.Contracts;
using GoodFood.Auth.Api.Models;
using GoodFood.Auth.Api.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace GoodFood.Auth.Api.IntegrationTests;

public sealed class RegistrationTests(
    CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task Register_creates_a_client_account()
    {
        using var client = factory.CreateClient();
        var request = new RegisterRequest
        {
            Email = "registered.user@example.com",
            Password = "ValidPassword123",
            FirstName = "  Jean  ",
            LastName = "  Dupont  "
        };

        var response = await client.PostAsJsonAsync("/api/auth/register", request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<RegisterResponse>();
        Assert.NotNull(body);
        Assert.NotEqual(Guid.Empty, body.Id);
        Assert.Equal(request.Email, body.Email);
        Assert.Equal("Jean", body.FirstName);
        Assert.Equal("Dupont", body.LastName);
        Assert.Equal(AppRoles.Client, body.Role.Name);

        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByEmailAsync(request.Email);

        Assert.NotNull(user);
        Assert.NotNull(user.PasswordHash);
        Assert.NotEqual(request.Password, user.PasswordHash);

        var passwordResult = userManager.PasswordHasher.VerifyHashedPassword(
            user,
            user.PasswordHash,
            request.Password);
        Assert.NotEqual(PasswordVerificationResult.Failed, passwordResult);

        var roles = await userManager.GetRolesAsync(user);
        Assert.Single(roles);
        Assert.Equal(AppRoles.Client, roles[0]);
    }

    [Fact]
    public async Task Register_rejects_missing_required_fields()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/register", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Register_rejects_an_invalid_email()
    {
        using var client = factory.CreateClient();
        var request = new RegisterRequest
        {
            Email = "invalid-email",
            Password = "ValidPassword123",
            FirstName = "Jean",
            LastName = "Dupont"
        };

        var response = await client.PostAsJsonAsync("/api/auth/register", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Register_rejects_a_short_password()
    {
        using var client = factory.CreateClient();
        var request = new RegisterRequest
        {
            Email = "short.password@example.com",
            Password = "TooShort",
            FirstName = "Jean",
            LastName = "Dupont"
        };

        var response = await client.PostAsJsonAsync("/api/auth/register", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Register_rejects_a_duplicate_email_ignoring_case()
    {
        using var client = factory.CreateClient();
        var firstRequest = new RegisterRequest
        {
            Email = "Duplicate.User@example.com",
            Password = "ValidPassword123",
            FirstName = "Jean",
            LastName = "Dupont"
        };
        var duplicateRequest = new RegisterRequest
        {
            Email = firstRequest.Email.ToUpperInvariant(),
            Password = "AnotherPassword123",
            FirstName = "Jeanne",
            LastName = "Durand"
        };

        var firstResponse = await client.PostAsJsonAsync(
            "/api/auth/register",
            firstRequest);
        var duplicateResponse = await client.PostAsJsonAsync(
            "/api/auth/register",
            duplicateRequest);

        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicateResponse.StatusCode);

        var problem = await duplicateResponse.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal("Email déjà utilisé", problem.Title);
        Assert.Equal(
            "Un compte utilise déjà cette adresse email.",
            problem.Detail);
    }
}
