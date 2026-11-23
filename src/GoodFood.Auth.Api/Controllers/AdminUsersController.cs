using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using GoodFood.Auth.Api.Contracts;
using GoodFood.Auth.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GoodFood.Auth.Api.Controllers;

[ApiController]
[Authorize(Roles = AppRoles.Admin)]
[Route("api/admin/users")]
public sealed class AdminUsersController(UserRoleService userRoleService)
    : ControllerBase
{
    [HttpPut("{userId:guid}/role")]
    [ProducesResponseType<AssignRoleResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AssignRoleResponse>> AssignRole(
        Guid userId,
        AssignRoleRequest request,
        CancellationToken cancellationToken)
    {
        var administratorIdValue = User.FindFirstValue(JwtRegisteredClaimNames.Sub);

        if (!Guid.TryParse(administratorIdValue, out var administratorId))
        {
            return Unauthorized();
        }

        var result = await userRoleService.AssignAsync(
            administratorId,
            userId,
            request.Role.Name,
            request.RestaurantId,
            cancellationToken);

        if (result.Status != RoleAssignmentStatus.Success)
        {
            return ToErrorResponse(result);
        }

        var user = result.User!;
        return Ok(new AssignRoleResponse(
            user.Id,
            user.Email!,
            user.FirstName,
            user.LastName,
            new RoleResponse(result.Role!),
            user.RestaurantId));
    }

    private ActionResult<AssignRoleResponse> ToErrorResponse(
        RoleAssignmentResult result)
    {
        return result.Status switch
        {
            RoleAssignmentStatus.UserNotFound => NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Utilisateur introuvable",
                Detail = result.Error
            }),
            RoleAssignmentStatus.SelfModification => Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Modification du rôle refusée",
                Detail = result.Error
            }),
            _ => BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Attribution du rôle invalide",
                Detail = result.Error
            })
        };
    }
}
