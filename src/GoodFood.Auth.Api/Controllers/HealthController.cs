using GoodFood.Auth.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GoodFood.Auth.Api.Controllers;

/// <summary>Réponse de la route de santé : <c>up</c> ou <c>down</c>.</summary>
public sealed record HealthResponse(string Status, string Database);

/// <summary>
/// Santé du service, sans authentification : Kong l'interroge toutes les 5 s et écarte l'Auth
/// après 3 échecs (SCRUM-126). Seule la base SQL Server est vérifiée.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("v1/health")]
public sealed class HealthController(
    AuthDbContext dbContext,
    ILogger<HealthController> logger) : ControllerBase
{
    /// <summary>Délai maximal du test de connexion : Kong attend une réponse rapide.</summary>
    public static readonly TimeSpan DatabaseTimeout = TimeSpan.FromSeconds(2);

    [HttpGet]
    [ProducesResponseType<HealthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Check(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(DatabaseTimeout);

        bool canConnect;
        try
        {
            canConnect = await dbContext.Database.CanConnectAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            canConnect = false;
        }

        if (canConnect)
        {
            return Ok(new HealthResponse("up", "up"));
        }

        logger.LogWarning("Base de données injoignable (santé).");
        return Problem(
            statusCode: StatusCodes.Status503ServiceUnavailable,
            title: "Base de données injoignable");
    }
}
