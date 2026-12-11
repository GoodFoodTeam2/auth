namespace GoodFood.Auth.Api.Email;

public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    public required string Host { get; init; }

    public int Port { get; init; }

    public required string FromAddress { get; init; }

    public required string FromName { get; init; }

    /// <summary>
    /// Délai d'envoi d'un e-mail. Un serveur SMTP qui ne répond pas ne doit pas bloquer la
    /// requête jusqu'au délai de Kong (10 s, SCRUM-126).
    /// </summary>
    public int TimeoutSeconds { get; init; } = 5;
}
