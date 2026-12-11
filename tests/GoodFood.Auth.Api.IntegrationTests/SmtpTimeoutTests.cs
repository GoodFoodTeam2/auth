using System.Diagnostics;
using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using GoodFood.Auth.Api.Email;
using Microsoft.Extensions.Options;

namespace GoodFood.Auth.Api.IntegrationTests;

public sealed class SmtpTimeoutTests
{
    [Fact]
    public async Task Send_fails_with_SmtpException_when_the_server_never_answers()
    {
        // Serveur qui accepte la connexion mais ne répond jamais (SMTP figé)
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var accept = listener.AcceptTcpClientAsync();

        var sender = new SmtpPasswordResetEmailSender(
            Options.Create(new SmtpOptions
            {
                Host = "127.0.0.1",
                Port = port,
                FromAddress = "no-reply@goodfood.test",
                FromName = "GoodFood",
                TimeoutSeconds = 1
            }),
            Options.Create(new PasswordResetOptions
            {
                FrontendUrl = "https://frontend.goodfood.test/reset-password",
                TokenLifetimeMinutes = 30
            }));

        var stopwatch = Stopwatch.StartNew();
        await Assert.ThrowsAsync<SmtpException>(() => sender.SendAsync(
            "user@example.com", "Jean", "token", CancellationToken.None));

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5),
            $"Envoi abandonné en {stopwatch.Elapsed.TotalSeconds:F1} s.");
        (await accept).Dispose();
    }
}
