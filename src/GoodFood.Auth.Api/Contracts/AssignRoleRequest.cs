using System.ComponentModel.DataAnnotations;

namespace GoodFood.Auth.Api.Contracts;

public sealed class AssignRoleRequest
{
    [Required]
    public required RoleRequest Role { get; init; }

    public Guid? RestaurantId { get; init; }
}

public sealed class RoleRequest
{
    [Required]
    [StringLength(64)]
    public string Name { get; init; } = string.Empty;
}
