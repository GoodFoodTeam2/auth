using GoodFood.Auth.Api.Security;
using Microsoft.AspNetCore.Identity;

namespace GoodFood.Auth.Api.Data;

public static class IdentityDataSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var roleManager = scope.ServiceProvider
            .GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        if (await roleManager.RoleExistsAsync(AppRoles.Client))
        {
            return;
        }

        var result = await roleManager.CreateAsync(
            new IdentityRole<Guid>(AppRoles.Client));

        if (!result.Succeeded)
        {
            var errors = string.Join(", ", result.Errors.Select(error => error.Description));
            throw new InvalidOperationException($"Unable to create the Client role: {errors}");
        }
    }
}
