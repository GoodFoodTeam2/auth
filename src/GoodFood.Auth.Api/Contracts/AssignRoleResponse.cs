namespace GoodFood.Auth.Api.Contracts;

public sealed record AssignRoleResponse(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    RoleResponse Role,
    Guid? RestaurantId);
