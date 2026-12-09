using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using GoodFood.Auth.Api.Contracts;
using GoodFood.Auth.Api.Models;
using GoodFood.Auth.Api.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace GoodFood.Auth.Api.IntegrationTests;

public sealed class RoleAuthorizationTests(
    CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task All_expected_roles_are_initialized()
    {
        _ = factory.Services;
        await using var scope = factory.Services.CreateAsyncScope();
        var roleManager = scope.ServiceProvider
            .GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        foreach (var role in AppRoles.All)
        {
            Assert.True(await roleManager.RoleExistsAsync(role));
        }
    }

    [Fact]
    public async Task Assign_role_requires_an_administrator()
    {
        using var anonymousClient = factory.CreateClient();
        var target = await RegisterAsync(
            anonymousClient,
            UniqueEmail("authorization-target"));

        var anonymousResponse = await anonymousClient.PutAsJsonAsync(
            $"/api/admin/users/{target.Id}/role",
            RoleRequest(AppRoles.Admin));

        var clientEmail = UniqueEmail("authorization-client");
        await RegisterAsync(anonymousClient, clientEmail);
        var clientTokens = await LoginAsync(anonymousClient, clientEmail);
        using var authenticatedClient = factory.CreateClient();
        authenticatedClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", clientTokens.AccessToken);

        var forbiddenResponse = await authenticatedClient.PutAsJsonAsync(
            $"/api/admin/users/{target.Id}/role",
            RoleRequest(AppRoles.Admin));

        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResponse.StatusCode);
    }

    [Fact]
    public async Task Administrator_assigns_franchise_and_revokes_sessions()
    {
        var administrator = await CreateAdministratorAsync("assign-franchise");
        using var client = administrator.Client;
        var targetEmail = UniqueEmail("franchise-target");
        var target = await RegisterAsync(client, targetEmail);
        var previousSession = await LoginAsync(client, targetEmail);
        var restaurantId = Guid.NewGuid();

        var response = await client.PutAsJsonAsync(
            $"/api/admin/users/{target.Id}/role",
            RoleRequest(AppRoles.Franchise, restaurantId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AssignRoleResponse>();
        Assert.NotNull(body);
        Assert.Equal(AppRoles.Franchise, body.Role.Name);
        Assert.Equal(restaurantId, body.RestaurantId);

        var rejectedRefresh = await client.PostAsJsonAsync(
            "/api/auth/refresh",
            new RefreshTokenRequest
            {
                RefreshToken = previousSession.RefreshToken
            });
        Assert.Equal(HttpStatusCode.Unauthorized, rejectedRefresh.StatusCode);

        var franchiseSession = await LoginAsync(client, targetEmail);
        var franchiseJwt = new JwtSecurityTokenHandler()
            .ReadJwtToken(franchiseSession.AccessToken);
        Assert.Equal(
            AppRoles.Franchise,
            franchiseJwt.Claims.Single(claim => claim.Type == AppClaims.Role).Value);
        Assert.Equal(
            restaurantId.ToString(),
            franchiseJwt.Claims.Single(
                claim => claim.Type == AppClaims.RestaurantId).Value);

        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByIdAsync(target.Id.ToString());
        Assert.NotNull(user);
        var roles = await userManager.GetRolesAsync(user);
        Assert.Single(roles);
        Assert.Equal(AppRoles.Franchise, roles[0]);
    }

    [Fact]
    public async Task Administrator_assigns_courier_without_restaurant()
    {
        var administrator = await CreateAdministratorAsync("assign-courier");
        using var client = administrator.Client;
        var targetEmail = UniqueEmail("courier-target");
        var target = await RegisterAsync(client, targetEmail);

        var response = await client.PutAsJsonAsync(
            $"/api/admin/users/{target.Id}/role",
            RoleRequest(AppRoles.Courier));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AssignRoleResponse>();
        Assert.NotNull(body);
        Assert.Equal(AppRoles.Courier, body.Role.Name);
        Assert.Null(body.RestaurantId);

        var session = await LoginAsync(client, targetEmail);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(session.AccessToken);
        Assert.Equal(
            AppRoles.Courier,
            jwt.Claims.Single(claim => claim.Type == AppClaims.Role).Value);
        Assert.DoesNotContain(
            jwt.Claims,
            claim => claim.Type == AppClaims.RestaurantId);
    }

    [Fact]
    public async Task Courier_cannot_be_associated_with_a_restaurant()
    {
        var administrator = await CreateAdministratorAsync("courier-restaurant");
        using var client = administrator.Client;
        var target = await RegisterAsync(client, UniqueEmail("courier-restaurant-target"));

        var response = await client.PutAsJsonAsync(
            $"/api/admin/users/{target.Id}/role",
            RoleRequest(AppRoles.Courier, Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Assigning_client_removes_the_restaurant_claim()
    {
        var administrator = await CreateAdministratorAsync("remove-restaurant");
        using var client = administrator.Client;
        var targetEmail = UniqueEmail("former-franchise");
        var target = await RegisterAsync(client, targetEmail);

        var franchiseResponse = await client.PutAsJsonAsync(
            $"/api/admin/users/{target.Id}/role",
            RoleRequest(AppRoles.Franchise, Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.OK, franchiseResponse.StatusCode);

        var clientResponse = await client.PutAsJsonAsync(
            $"/api/admin/users/{target.Id}/role",
            RoleRequest(AppRoles.Client));

        Assert.Equal(HttpStatusCode.OK, clientResponse.StatusCode);
        var body = await clientResponse.Content.ReadFromJsonAsync<AssignRoleResponse>();
        Assert.NotNull(body);
        Assert.Equal(AppRoles.Client, body.Role.Name);
        Assert.Null(body.RestaurantId);

        var session = await LoginAsync(client, targetEmail);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(session.AccessToken);
        Assert.Equal(
            AppRoles.Client,
            jwt.Claims.Single(claim => claim.Type == AppClaims.Role).Value);
        Assert.DoesNotContain(
            jwt.Claims,
            claim => claim.Type == AppClaims.RestaurantId);
    }

    [Fact]
    public async Task Assignment_validates_role_and_restaurant_rules()
    {
        var administrator = await CreateAdministratorAsync("invalid-role");
        using var client = administrator.Client;
        var target = await RegisterAsync(client, UniqueEmail("invalid-target"));

        var internalService = await client.PutAsJsonAsync(
            $"/api/admin/users/{target.Id}/role",
            RoleRequest(AppRoles.InternalService));
        var franchiseWithoutRestaurant = await client.PutAsJsonAsync(
            $"/api/admin/users/{target.Id}/role",
            RoleRequest(AppRoles.Franchise));
        var clientWithRestaurant = await client.PutAsJsonAsync(
            $"/api/admin/users/{target.Id}/role",
            RoleRequest(AppRoles.Client, Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.BadRequest, internalService.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, franchiseWithoutRestaurant.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, clientWithRestaurant.StatusCode);
    }

    [Fact]
    public async Task Administrator_cannot_modify_own_role()
    {
        var administrator = await CreateAdministratorAsync("self-role");
        using var client = administrator.Client;

        var response = await client.PutAsJsonAsync(
            $"/api/admin/users/{administrator.Id}/role",
            RoleRequest(AppRoles.Client));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Assign_role_returns_not_found_for_unknown_user()
    {
        var administrator = await CreateAdministratorAsync("unknown-user");
        using var client = administrator.Client;

        var response = await client.PutAsJsonAsync(
            $"/api/admin/users/{Guid.NewGuid()}/role",
            RoleRequest(AppRoles.Client));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private async Task<AdministratorContext> CreateAdministratorAsync(string prefix)
    {
        var client = factory.CreateClient();
        var email = UniqueEmail(prefix);
        var account = await RegisterAsync(client, email);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByIdAsync(account.Id.ToString());
            Assert.NotNull(user);
            var currentRoles = await userManager.GetRolesAsync(user);
            var removeResult = await userManager.RemoveFromRolesAsync(
                user,
                currentRoles);
            var addResult = await userManager.AddToRoleAsync(user, AppRoles.Admin);
            Assert.True(removeResult.Succeeded);
            Assert.True(addResult.Succeeded);
        }

        var tokens = await LoginAsync(client, email);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

        return new AdministratorContext(client, account.Id);
    }

    private static async Task<RegisterResponse> RegisterAsync(
        HttpClient client,
        string email)
    {
        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest
            {
                Email = email,
                Password = "ValidPassword123",
                FirstName = "Jean",
                LastName = "Dupont"
            });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var account = await response.Content.ReadFromJsonAsync<RegisterResponse>();
        Assert.NotNull(account);
        return account;
    }

    private static async Task<TokenResponse> LoginAsync(
        HttpClient client,
        string email)
    {
        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest
            {
                Email = email,
                Password = "ValidPassword123"
            });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var tokens = await response.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(tokens);
        return tokens;
    }

    private static AssignRoleRequest RoleRequest(
        string role,
        Guid? restaurantId = null) => new()
    {
        Role = new RoleRequest { Name = role },
        RestaurantId = restaurantId
    };

    private static string UniqueEmail(string prefix) =>
        $"{prefix}.{Guid.NewGuid():N}@example.com";

    private sealed record AdministratorContext(HttpClient Client, Guid Id);
}
