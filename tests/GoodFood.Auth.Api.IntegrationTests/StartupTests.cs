using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace GoodFood.Auth.Api.IntegrationTests;

public sealed class StartupTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public StartupTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public void Application_starts()
    {
        var environment = _factory.Services.GetRequiredService<IWebHostEnvironment>();

        Assert.NotNull(environment);
    }
}
