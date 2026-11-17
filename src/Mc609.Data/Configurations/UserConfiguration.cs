using Mc609.Data.Entities;
using Mc609.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mc609.Data.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> entity)
    {
        entity.ToTable("users", "identity", table =>
            table.HasCheckConstraint(
                "ck_users_status",
                "status IN ('pending', 'active', 'disabled')"));

        entity.HasKey(x => x.Id);
        entity.Property(x => x.UserName).HasMaxLength(Mc609Limits.UserNameMaxLength).IsRequired();
        entity.Property(x => x.NormalizedUserName).HasMaxLength(Mc609Limits.UserNameMaxLength).IsRequired();
        entity.Property(x => x.Email).HasMaxLength(Mc609Limits.EmailMaxLength);
        entity.Property(x => x.NormalizedEmail).HasMaxLength(Mc609Limits.EmailMaxLength);
        entity.Property(x => x.DisplayName).HasMaxLength(Mc609Limits.DisplayNameMaxLength).IsRequired();
        entity.Property(x => x.Status).HasMaxLength(16).IsRequired();

        entity.HasIndex(x => x.NormalizedUserName).IsUnique();
        entity.HasIndex(x => x.NormalizedEmail).IsUnique().HasFilter("normalized_email IS NOT NULL");
        entity.HasIndex(x => x.Status);

        entity.HasMany(x => x.Credentials)
            .WithOne(x => x.User)
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasMany(x => x.Passkeys)
            .WithOne(x => x.User)
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasMany(x => x.GroupMembers)
            .WithOne(x => x.User)
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}
