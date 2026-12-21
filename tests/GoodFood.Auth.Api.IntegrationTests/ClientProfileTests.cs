using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using GoodFood.Auth.Api.Contracts;
using GoodFood.Auth.Api.Models;
using GoodFood.Auth.Api.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace GoodFood.Auth.Api.IntegrationTests;

public sealed class ClientProfileTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    private const string ProfilePath = "/api/auth/me";
    private const string PasswordPath = ProfilePath + "/password";
    private const string OriginalPassword = "Ancien mot de passe test";
    private const string NewPassword = "Nouveau mot de passe test";

    [Fact]
    public async Task Profile_requires_an_authenticated_client()
    {
        using var client = factory.CreateClient();
        var profile = new { FirstName = "Camille", LastName = "Dupont" };
        var password = new { CurrentPassword = OriginalPassword, NewPassword };
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(ProfilePath)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PatchAsJsonAsync(ProfilePath, profile)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync(PasswordPath, password)).StatusCode);

        var email = await RegisterAsync(client);
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByEmailAsync(email))!;
        Assert.True((await users.RemoveFromRoleAsync(user, AppRoles.Client)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, AppRoles.Courier)).Succeeded);
        await AuthorizeAsync(client, email);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(ProfilePath)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsJsonAsync(ProfilePath, profile)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(PasswordPath, password)).StatusCode);
    }

    [Fact]
    public async Task Update_validates_names_and_changes_only_the_authenticated_profile()
    {
        using var client = factory.CreateClient();
        using var otherClient = factory.CreateClient();
        var email = await RegisterAsync(client);
        var otherEmail = await RegisterAsync(otherClient);
        await AuthorizeAsync(client, email);
        await AuthorizeAsync(otherClient, otherEmail);
        var otherProfile = await otherClient.GetFromJsonAsync<ClientProfile>(ProfilePath);

        var read = await client.GetAsync(ProfilePath);
        Assert.True(read.Headers.CacheControl?.NoStore);
        var original = (await read.Content.ReadFromJsonAsync<ClientProfile>())!;
        Assert.Equal(email, original.Email);

        var invalid = await client.PatchAsJsonAsync(ProfilePath, new { FirstName = " ", LastName = "Dupont" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(original, await client.GetFromJsonAsync<ClientProfile>(ProfilePath));

        var response = await client.PatchAsJsonAsync(ProfilePath, new
        {
            otherProfile!.Id,
            Email = otherEmail,
            FirstName = " Camille ",
            LastName = " Dupont "
        });
        response.EnsureSuccessStatusCode();

        var expected = original with { FirstName = "Camille", LastName = "Dupont" };
        Assert.Equal(expected, await response.Content.ReadFromJsonAsync<ClientProfile>());
        Assert.Equal(expected, await client.GetFromJsonAsync<ClientProfile>(ProfilePath));
        Assert.Equal(otherProfile, await otherClient.GetFromJsonAsync<ClientProfile>(ProfilePath));
    }

    [Fact]
    public async Task Password_change_validates_inputs_and_revokes_refresh_sessions()
    {
        using var client = factory.CreateClient();
        var email = await RegisterAsync(client);
        var otherSession = await AuthorizeAsync(client, email);
        var currentSession = await AuthorizeAsync(client, email);

        var incorrect = await client.PutAsJsonAsync(PasswordPath, new
        {
            CurrentPassword = "Mot de passe incorrect",
            NewPassword
        });
        Assert.Equal(HttpStatusCode.BadRequest, incorrect.StatusCode);
        var details = await incorrect.Content.ReadFromJsonAsync<Dictionary<string, System.Text.Json.JsonElement>>();
        Assert.Contains("L’ancien mot de passe est incorrect.", details!["errors"].GetProperty("currentPassword")[0].GetString());

        var weak = await client.PutAsJsonAsync(PasswordPath, new
        {
            CurrentPassword = OriginalPassword,
            NewPassword = "court"
        });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);

        var changed = await client.PutAsJsonAsync(PasswordPath, new
        {
            CurrentPassword = OriginalPassword,
            NewPassword
        });
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);

        var previousLogin = await client.PostAsJsonAsync("/api/auth/login", new { email, Password = OriginalPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, previousLogin.StatusCode);
        var newLogin = await client.PostAsJsonAsync("/api/auth/login", new { email, Password = NewPassword });
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);

        foreach (var session in new[] { otherSession, currentSession })
        {
            var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new { session.RefreshToken });
            Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByEmailAsync(email))!;
        Assert.NotEqual(NewPassword, user.PasswordHash);
        Assert.True(await users.CheckPasswordAsync(user, NewPassword));
    }

    private static async Task<string> RegisterAsync(HttpClient client)
    {
        var email = $"profil-{Guid.NewGuid():N}@example.test";
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            Password = OriginalPassword,
            FirstName = "Léa",
            LastName = "Bernard"
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return email;
    }

    private static async Task<TokenResponse> AuthorizeAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, Password = OriginalPassword });
        response.EnsureSuccessStatusCode();
        var tokens = (await response.Content.ReadFromJsonAsync<TokenResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        return tokens;
    }
}
