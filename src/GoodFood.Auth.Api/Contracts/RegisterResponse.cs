namespace GoodFood.Auth.Api.Contracts;

public sealed record RegisterResponse(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    RoleResponse Role);
