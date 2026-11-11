using GoodFood.Auth.Api.Data;
using GoodFood.Auth.Api.Email;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace GoodFood.Auth.Api.IntegrationTests;

public sealed class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly string _databaseName = $"GoodFoodAuthTests-{Guid.NewGuid()}";

    public TestTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);

    public FakePasswordResetEmailSender EmailSender { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:SigningKey"] = "test-signing-key-with-at-least-32-bytes",
                ["PasswordReset:FrontendUrl"] =
                    "https://frontend.goodfood.test/reset-password"
            });
        });

        builder.ConfigureLogging(logging => logging.ClearProviders());

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AuthDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AuthDbContext>>();
            services.RemoveAll<TimeProvider>();
            services.RemoveAll<IPasswordResetEmailSender>();
            services.RemoveAll<IDataProtectionProvider>();

            services.AddDbContext<AuthDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName));
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<IPasswordResetEmailSender>(EmailSender);
            services.AddSingleton<IDataProtectionProvider>(
                new EphemeralDataProtectionProvider());
        });
    }
}
