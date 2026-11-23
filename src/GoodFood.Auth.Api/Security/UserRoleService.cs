using GoodFood.Auth.Api.Data;
using GoodFood.Auth.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GoodFood.Auth.Api.Security;

public sealed class UserRoleService(
    AuthDbContext dbContext,
    ILookupNormalizer lookupNormalizer,
    TimeProvider timeProvider)
{
    public async Task<RoleAssignmentResult> AssignAsync(
        Guid administratorId,
        Guid userId,
        string requestedRole,
        Guid? restaurantId,
        CancellationToken cancellationToken)
    {
        if (administratorId == userId)
        {
            return RoleAssignmentResult.Failure(
                RoleAssignmentStatus.SelfModification,
                "Un administrateur ne peut pas modifier son propre rôle.");
        }

        var roleName = AppRoles.UserAssignable.SingleOrDefault(role =>
            string.Equals(role, requestedRole.Trim(), StringComparison.OrdinalIgnoreCase));

        if (roleName is null)
        {
            return RoleAssignmentResult.Failure(
                RoleAssignmentStatus.InvalidRole,
                "Le rôle demandé ne peut pas être attribué à un utilisateur.");
        }

        if (roleName == AppRoles.Franchise
            && (restaurantId is null || restaurantId == Guid.Empty))
        {
            return RoleAssignmentResult.Failure(
                RoleAssignmentStatus.InvalidRestaurant,
                "Le rôle Franchise exige un restaurantId GUID non vide.");
        }

        if (roleName != AppRoles.Franchise && restaurantId is not null)
        {
            return RoleAssignmentResult.Failure(
                RoleAssignmentStatus.InvalidRestaurant,
                "Seul le rôle Franchise peut être associé à un restaurant.");
        }

        var user = await dbContext.Users.SingleOrDefaultAsync(
            value => value.Id == userId,
            cancellationToken);

        if (user is null)
        {
            return RoleAssignmentResult.Failure(
                RoleAssignmentStatus.UserNotFound,
                "L'utilisateur demandé n'existe pas.");
        }

        var normalizedRoleName = lookupNormalizer.NormalizeName(roleName);
        var role = await dbContext.Roles.SingleAsync(
            value => value.NormalizedName == normalizedRoleName,
            cancellationToken);
        var currentRoles = await dbContext.UserRoles
            .Where(value => value.UserId == userId)
            .ToListAsync(cancellationToken);
        var desiredRoleExists = currentRoles.Any(value => value.RoleId == role.Id);

        dbContext.UserRoles.RemoveRange(
            currentRoles.Where(value => value.RoleId != role.Id));

        if (!desiredRoleExists)
        {
            dbContext.UserRoles.Add(new IdentityUserRole<Guid>
            {
                UserId = userId,
                RoleId = role.Id
            });
        }

        user.RestaurantId = roleName == AppRoles.Franchise
            ? restaurantId
            : null;

        var now = timeProvider.GetUtcNow();
        var activeSessions = await dbContext.RefreshSessions
            .Where(session => session.UserId == userId
                && session.RevokedAtUtc == null
                && session.ExpiresAtUtc > now)
            .ToListAsync(cancellationToken);

        foreach (var session in activeSessions)
        {
            session.RevokedAtUtc = now;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return RoleAssignmentResult.Success(user, roleName);
    }
}

public enum RoleAssignmentStatus
{
    Success,
    UserNotFound,
    InvalidRole,
    InvalidRestaurant,
    SelfModification
}

public sealed record RoleAssignmentResult(
    RoleAssignmentStatus Status,
    ApplicationUser? User,
    string? Role,
    string? Error)
{
    public static RoleAssignmentResult Success(
        ApplicationUser user,
        string role) => new(
        RoleAssignmentStatus.Success,
        user,
        role,
        null);

    public static RoleAssignmentResult Failure(
        RoleAssignmentStatus status,
        string error) => new(status, null, null, error);
}
