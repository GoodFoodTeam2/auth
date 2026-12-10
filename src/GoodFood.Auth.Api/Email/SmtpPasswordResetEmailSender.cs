using System.Net.Mail;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace GoodFood.Auth.Api.Email;

public sealed class SmtpPasswordResetEmailSender(
    IOptions<SmtpOptions> smtpOptions,
    IOptions<PasswordResetOptions> passwordResetOptions)
    : IPasswordResetEmailSender
{
    private readonly SmtpOptions _smtpOptions = smtpOptions.Value;
    private readonly PasswordResetOptions _passwordResetOptions =
        passwordResetOptions.Value;

    public async Task SendAsync(
        string email,
        string firstName,
        string token,
        CancellationToken cancellationToken)
    {
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var resetUrl = QueryHelpers.AddQueryString(
            _passwordResetOptions.FrontendUrl,
            new Dictionary<string, string?>
            {
                ["email"] = email,
                ["token"] = encodedToken
            });

        using var message = new MailMessage
        {
            From = new MailAddress(
                _smtpOptions.FromAddress,
                _smtpOptions.FromName),
            Subject = "Réinitialisation de votre mot de passe GoodFood",
            Body = $"""
                Bonjour {firstName},

                Utilisez ce lien pour réinitialiser votre mot de passe :
                {resetUrl}

                Ce lien expire dans {_passwordResetOptions.TokenLifetimeMinutes} minutes.
                """
        };
        message.To.Add(email);

        using var smtpClient = new SmtpClient(_smtpOptions.Host, _smtpOptions.Port)
        {
            EnableSsl = false,
            UseDefaultCredentials = false
        };

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_smtpOptions.TimeoutSeconds));
        try
        {
            await smtpClient.SendMailAsync(message, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Délai dépassé : traité comme un échec d'envoi (journalisé, réponse inchangée)
            throw new SmtpException(
                $"Serveur SMTP sans réponse après {_smtpOptions.TimeoutSeconds} s.");
        }
    }
}
