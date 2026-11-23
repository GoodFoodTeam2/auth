using GoodFood.Auth.Api.Contracts;
using GoodFood.Auth.Api.Security;
using Microsoft.AspNetCore.Mvc;

namespace GoodFood.Auth.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class SessionsController(SessionService sessionService) : ControllerBase
{
    [HttpPost("login")]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<TokenResponse>> Login(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        var session = await sessionService.LoginAsync(
            request.Email,
            request.Password,
            cancellationToken);

        if (session is null)
        {
            return Unauthorized(CreateUnauthorizedProblem("Identifiants invalides."));
        }

        return Ok(TokenResponse.FromSession(session));
    }

    [HttpPost("refresh")]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<TokenResponse>> Refresh(
        RefreshTokenRequest request,
        CancellationToken cancellationToken)
    {
        var session = await sessionService.RefreshAsync(
            request.RefreshToken,
            cancellationToken);

        if (session is null)
        {
            return Unauthorized(CreateUnauthorizedProblem(
                "Le refresh token est invalide, expiré ou révoqué."));
        }

        return Ok(TokenResponse.FromSession(session));
    }

    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Logout(
        LogoutRequest request,
        CancellationToken cancellationToken)
    {
        var revoked = await sessionService.LogoutAsync(
            request.RefreshToken,
            cancellationToken);

        if (!revoked)
        {
            return Unauthorized(CreateUnauthorizedProblem(
                "Le refresh token est invalide, expiré ou révoqué."));
        }

        return NoContent();
    }

    private static ProblemDetails CreateUnauthorizedProblem(string detail) => new()
    {
        Status = StatusCodes.Status401Unauthorized,
        Title = "Authentification refusée",
        Detail = detail
    };
}
