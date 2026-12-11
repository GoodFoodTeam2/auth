using System.Net;
using System.Net.Http.Json;
using GoodFood.Auth.Api.Controllers;
using GoodFood.Auth.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoodFood.Auth.Api.IntegrationTests;

public sealed class HealthTests(CustomWebApplicationFactory factory)
    : IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task Health_is_up_without_a_token_when_the_database_answers()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/v1/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<HealthResponse>();
        Assert.Equal(new HealthResponse("up", "up"), body);
    }

    [Fact]
    public async Task Health_answers_503_quickly_when_the_database_is_unreachable()
    {
        // SQL Server sur un port fermé : la connexion échoue
        var options = new DbContextOptionsBuilder<AuthDbContext>()
            .UseSqlServer("Server=127.0.0.1,1;Database=GoodFoodAuth;User Id=sa;Password=x;"
                + "TrustServerCertificate=True;Connect Timeout=1")
            .Options;
        await using var dbContext = new AuthDbContext(options);
        var controller = new HealthController(dbContext, NullLogger<HealthController>.Instance);

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var result = await controller.Check(CancellationToken.None);

        var problem = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, problem.StatusCode);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5),
            $"Réponse en {stopwatch.Elapsed.TotalSeconds:F1} s.");
    }
}
