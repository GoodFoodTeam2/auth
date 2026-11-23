using Microsoft.AspNetCore.Identity;

namespace GoodFood.Auth.Api.Models;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public required string FirstName { get; set; }

    public required string LastName { get; set; }

    public Guid? RestaurantId { get; set; }
}
