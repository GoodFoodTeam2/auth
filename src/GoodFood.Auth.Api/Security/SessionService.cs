using GoodFood.Auth.Api.Data;
using GoodFood.Auth.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GoodFood.Auth.Api.Security;

public sealed class SessionService(
    AuthDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    TokenService tokenService,
    TimeProvider timeProvider)
{
    public async Task<SessionTokens?> LoginAsync(
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(email.Trim());

        if (user is null || !await userManager.CheckPasswordAsync(user, password))
        {
            return null;
        }

        return await CreateSessionAsync(user, cancellationToken);
    }

    public async Task<SessionTokens?> RefreshAsync(
        string refreshToken,
        CancellationToken cancellationToken)
    {
        var tokenHash = TokenService.HashRefreshToken(refreshToken);
        var session = await dbContext.RefreshSessions
            .Include(value => value.User)
            .SingleOrDefaultAsync(
                value => value.TokenHash == tokenHash,
                cancellationToken);
        var now = timeProvider.GetUtcNow();

        if (session is null || !session.IsActive(now))
        {
            return null;
        }

        session.RevokedAtUtc = now;

        return await CreateSessionAsync(session.User, cancellationToken);
    }

    public async Task<bool> LogoutAsync(
        string refreshToken,
        CancellationToken cancellationToken)
    {
        var tokenHash = TokenService.HashRefreshToken(refreshToken);
        var session = await dbContext.RefreshSessions.SingleOrDefaultAsync(
            value => value.TokenHash == tokenHash,
            cancellationToken);
        var now = timeProvider.GetUtcNow();

        if (session is null || !session.IsActive(now))
        {
            return false;
        }

        session.RevokedAtUtc = now;
        await dbContext.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task RevokeRefreshSessionsAsync(Guid userId, CancellationToken cancellationToken)
    {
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
    }

    private async Task<SessionTokens> CreateSessionAsync(
        ApplicationUser user,
        CancellationToken cancellationToken)
    {
        var roles = await userManager.GetRolesAsync(user);

        if (roles.Count != 1)
        {
            throw new InvalidOperationException(
                $"User '{user.Id}' must have exactly one role.");
        }

        var role = roles[0];
        var accessToken = tokenService.CreateAccessToken(user, role);
        var refreshToken = tokenService.CreateRefreshToken();

        dbContext.RefreshSessions.Add(new RefreshSession
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = refreshToken.Hash,
            CreatedAtUtc = timeProvider.GetUtcNow(),
            ExpiresAtUtc = refreshToken.ExpiresAtUtc
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new SessionTokens(
            accessToken.Value,
            accessToken.ExpiresAtUtc,
            refreshToken.Value,
            refreshToken.ExpiresAtUtc);
    }
}

public sealed record SessionTokens(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAtUtc);
