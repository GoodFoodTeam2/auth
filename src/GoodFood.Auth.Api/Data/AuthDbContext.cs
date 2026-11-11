using GoodFood.Auth.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace GoodFood.Auth.Api.Data;

public sealed class AuthDbContext(
    DbContextOptions<AuthDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<RefreshSession> RefreshSessions => Set<RefreshSession>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(user =>
        {
            user.Property(value => value.FirstName)
                .HasMaxLength(100)
                .IsRequired();

            user.Property(value => value.LastName)
                .HasMaxLength(100)
                .IsRequired();
        });

        builder.Entity<RefreshSession>(session =>
        {
            session.HasKey(value => value.Id);

            session.Property(value => value.TokenHash)
                .HasMaxLength(64)
                .IsRequired();

            session.HasIndex(value => value.TokenHash)
                .IsUnique();

            session.HasIndex(value => value.UserId);

            session.HasOne(value => value.User)
                .WithMany()
                .HasForeignKey(value => value.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
