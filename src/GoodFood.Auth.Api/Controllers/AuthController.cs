using GoodFood.Auth.Api.Contracts;
using GoodFood.Auth.Api.Models;
using GoodFood.Auth.Api.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace GoodFood.Auth.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(UserManager<ApplicationUser> userManager) : ControllerBase
{
    [HttpPost("register")]
    [ProducesResponseType<RegisterResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RegisterResponse>> Register(RegisterRequest request)
    {
        var email = request.Email.Trim();
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = email,
            UserName = email,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim()
        };

        var creationResult = await userManager.CreateAsync(user, request.Password);

        if (!creationResult.Succeeded)
        {
            if (HasDuplicateEmailError(creationResult))
            {
                return Conflict(new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Email déjà utilisé",
                    Detail = "Un compte utilise déjà cette adresse email."
                });
            }

            return BadRequest(CreateValidationProblem(creationResult));
        }

        var roleResult = await userManager.AddToRoleAsync(user, AppRoles.Client);

        if (!roleResult.Succeeded)
        {
            await userManager.DeleteAsync(user);

            return Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "Impossible d'attribuer le rôle Client au compte.");
        }

        var response = new RegisterResponse(
            user.Id,
            user.Email!,
            user.FirstName,
            user.LastName,
            new RoleResponse(AppRoles.Client));

        return StatusCode(StatusCodes.Status201Created, response);
    }

    private static bool HasDuplicateEmailError(IdentityResult result)
    {
        return result.Errors.Any(error =>
            error.Code is "DuplicateEmail" or "DuplicateUserName");
    }

    private static ValidationProblemDetails CreateValidationProblem(IdentityResult result)
    {
        var errors = result.Errors
            .GroupBy(error => error.Code.StartsWith("Password", StringComparison.Ordinal)
                ? nameof(RegisterRequest.Password)
                : string.Empty)
            .ToDictionary(
                group => group.Key,
                group => group.Select(error => error.Description).ToArray());

        return new ValidationProblemDetails(errors)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Une ou plusieurs erreurs de validation sont survenues."
        };
    }
}
