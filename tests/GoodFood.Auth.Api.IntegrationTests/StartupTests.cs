using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace GoodFood.Auth.Api.IntegrationTests;

public sealed class StartupTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public StartupTests(CustomWebApplicationFactory factory)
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
