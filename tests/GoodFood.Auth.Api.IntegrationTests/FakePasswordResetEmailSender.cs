using System.Collections.Concurrent;
using GoodFood.Auth.Api.Email;

namespace GoodFood.Auth.Api.IntegrationTests;

public sealed class FakePasswordResetEmailSender : IPasswordResetEmailSender
{
    public ConcurrentQueue<PasswordResetEmail> Messages { get; } = new();

    public Task SendAsync(
        string email,
        string firstName,
        string token,
        CancellationToken cancellationToken)
    {
        Messages.Enqueue(new PasswordResetEmail(email, firstName, token));
        return Task.CompletedTask;
    }
}

public sealed record PasswordResetEmail(
    string Email,
    string FirstName,
    string Token);
