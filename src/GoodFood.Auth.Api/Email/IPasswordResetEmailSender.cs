namespace GoodFood.Auth.Api.Email;

public interface IPasswordResetEmailSender
{
    Task SendAsync(
        string email,
        string firstName,
        string token,
        CancellationToken cancellationToken);
}
