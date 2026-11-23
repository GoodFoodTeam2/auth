namespace GoodFood.Auth.Api.Security;

public static class AppRoles
{
    public const string Client = "Client";

    public const string Franchise = "Franchise";

    public const string Admin = "Admin";

    public const string InternalService = "InternalService";

    public static IReadOnlyCollection<string> All { get; } =
        [Client, Franchise, Admin, InternalService];

    public static IReadOnlyCollection<string> UserAssignable { get; } =
        [Client, Franchise, Admin];
}
