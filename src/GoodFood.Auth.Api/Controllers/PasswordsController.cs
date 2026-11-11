using System.Net.Mail;
using System.Text;
using GoodFood.Auth.Api.Contracts;
using GoodFood.Auth.Api.Data;
using GoodFood.Auth.Api.Email;
using GoodFood.Auth.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace GoodFood.Auth.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class PasswordsController(
    UserManager<ApplicationUser> userManager,
    AuthDbContext dbContext,
    IPasswordResetEmailSender emailSender,
    TimeProvider timeProvider,
    ILogger<PasswordsController> logger) : ControllerBase
{
    [HttpPost("forgot-password")]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> ForgotPassword(
        ForgotPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());

        if (user is not null)
        {
            var token = await userManager.GeneratePasswordResetTokenAsync(user);

            try
            {
                await emailSender.SendAsync(
                    user.Email!,
                    user.FirstName,
                    token,
                    cancellationToken);
            }
            catch (SmtpException exception)
            {
                logger.LogWarning(
                    exception,
                    "Password reset email delivery failed.");
            }
        }

        return Accepted();
    }

    [HttpPost("reset-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword(
        ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        var token = DecodeToken(request.Token);

        if (user is null || token is null)
        {
            return BadRequest(CreateInvalidTokenProblem());
        }

        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var result = await userManager.ResetPasswordAsync(
            user,
            token,
            request.NewPassword);

        if (!result.Succeeded)
        {
            if (result.Errors.Any(error => error.Code == "InvalidToken"))
            {
                return BadRequest(CreateInvalidTokenProblem());
            }

            return BadRequest(CreateValidationProblem(result));
        }

        var now = timeProvider.GetUtcNow();
        var activeSessions = await dbContext.RefreshSessions
            .Where(session => session.UserId == user.Id
                && session.RevokedAtUtc == null
                && session.ExpiresAtUtc > now)
            .ToListAsync(cancellationToken);

        foreach (var session in activeSessions)
        {
            session.RevokedAtUtc = now;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return NoContent();
    }

    private static string? DecodeToken(string encodedToken)
    {
        try
        {
            return Encoding.UTF8.GetString(
                WebEncoders.Base64UrlDecode(encodedToken));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static ValidationProblemDetails CreateInvalidTokenProblem() => new(
        new Dictionary<string, string[]>
        {
            [nameof(ResetPasswordRequest.Token)] =
                ["Le jeton de réinitialisation est invalide ou expiré."]
        })
    {
        Status = StatusCodes.Status400BadRequest,
        Title = "La réinitialisation du mot de passe a échoué."
    };

    private static ValidationProblemDetails CreateValidationProblem(
        IdentityResult result) => new(
        new Dictionary<string, string[]>
        {
            [nameof(ResetPasswordRequest.NewPassword)] = result.Errors
                .Select(error => error.Description)
                .ToArray()
        })
    {
        Status = StatusCodes.Status400BadRequest,
        Title = "La réinitialisation du mot de passe a échoué."
    };
}
