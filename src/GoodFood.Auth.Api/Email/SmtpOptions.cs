namespace GoodFood.Auth.Api.Email;

public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    public required string Host { get; init; }

    public int Port { get; init; }

    public required string FromAddress { get; init; }

    public required string FromName { get; init; }
}
