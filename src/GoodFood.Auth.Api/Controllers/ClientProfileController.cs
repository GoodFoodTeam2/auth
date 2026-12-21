using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using GoodFood.Auth.Api.Contracts;
using GoodFood.Auth.Api.Data;
using GoodFood.Auth.Api.Models;
using GoodFood.Auth.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GoodFood.Auth.Api.Controllers;

[ApiController]
[Authorize(Roles = AppRoles.Client)]
[Route("api/auth/me")]
public sealed class ClientProfileController(
    UserManager<ApplicationUser> userManager,
    AuthDbContext dbContext,
    SessionService sessionService) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<ClientProfile>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ClientProfile>> Get()
    {
        var user = await FindClientAsync();
        if (user is null) return Forbid();

        return ToProfile(user);
    }

    [HttpPatch]
    [ProducesResponseType<ClientProfile>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ClientProfile>> Update(UpdateClientProfileRequest request)
    {
        var user = await FindClientAsync();
        if (user is null) return Forbid();

        user.FirstName = request.FirstName.Trim();
        user.LastName = request.LastName.Trim();
        var result = await userManager.UpdateAsync(user);

        if (!result.Succeeded)
        {
            return Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Le profil n’a pas pu être enregistré. Réessayez.");
        }

        return ToProfile(user);
    }

    [HttpPut("password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ChangePassword(
        ChangeClientPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var user = await FindClientAsync();
        if (user is null) return Forbid();

        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var result = await userManager.ChangePasswordAsync(
            user, request.CurrentPassword, request.NewPassword);

        if (!result.Succeeded)
        {
            if (result.Errors.Any(error => error.Code == "ConcurrencyFailure"))
            {
                return Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "Le mot de passe n’a pas pu être enregistré. Réessayez.");
            }

            var incorrectPassword = result.Errors.Any(error => error.Code == "PasswordMismatch");
            var field = incorrectPassword ? "currentPassword" : "newPassword";
            ModelState.AddModelError(field, incorrectPassword
                ? "L’ancien mot de passe est incorrect."
                : "Le nouveau mot de passe ne respecte pas les règles de sécurité.");
            return ValidationProblem(ModelState);
        }

        await sessionService.RevokeRefreshSessionsAsync(user.Id, cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return NoContent();
    }

    private async Task<ApplicationUser?> FindClientAsync()
    {
        var subject = User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!Guid.TryParse(subject, out var userId)) return null;

        var user = await userManager.FindByIdAsync(userId.ToString());
        return user is not null && await userManager.IsInRoleAsync(user, AppRoles.Client)
            ? user
            : null;
    }

    private static ClientProfile ToProfile(ApplicationUser user) =>
        new(user.Id, user.Email!, user.FirstName, user.LastName);
}
