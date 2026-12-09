namespace GoodFood.Auth.Api.Security;

public static class AppRoles
{
    public const string Client = "Client";

    public const string Franchise = "Franchise";

    public const string Admin = "Admin";

    public const string InternalService = "InternalService";

    /// <summary>
    /// Livreur : prend en charge les livraisons et envoie sa position (microservice Livraison).
    /// </summary>
    public const string Courier = "Courier";

    public static IReadOnlyCollection<string> All { get; } =
        [Client, Franchise, Admin, InternalService, Courier];

    public static IReadOnlyCollection<string> UserAssignable { get; } =
        [Client, Franchise, Admin, Courier];
}
