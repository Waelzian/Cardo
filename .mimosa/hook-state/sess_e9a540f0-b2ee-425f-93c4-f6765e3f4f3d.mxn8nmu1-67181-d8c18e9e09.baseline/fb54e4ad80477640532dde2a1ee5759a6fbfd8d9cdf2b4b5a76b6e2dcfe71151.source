using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class RoleConfiguration : IEntityTypeConfiguration<Role>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<Role> entity)
    {
        entity.ToTable("roles", "identity");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(64).IsRequired();
        entity.Property(x => x.NormalizedName).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(256);
        entity.HasIndex(x => x.NormalizedName).IsUnique();

        entity.HasMany(x => x.Permissions)
            .WithOne(x => x.Role)
            .HasForeignKey(x => x.RoleId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasMany(x => x.Assignments)
            .WithOne(x => x.Role)
            .HasForeignKey(x => x.RoleId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<RolePermission> entity)
    {
        entity.ToTable("role_permissions", "identity");
        entity.HasKey(x => new { x.RoleId, x.Permission });
        entity.Property(x => x.Permission).HasMaxLength(64).IsRequired();
    }
}

public sealed class RoleAssignmentConfiguration : IEntityTypeConfiguration<RoleAssignment>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<RoleAssignment> entity)
    {
        entity.ToTable("role_assignments", "identity", table =>
            table.HasCheckConstraint(
                "ck_role_assignments_principal",
                "(user_id IS NOT NULL) <> (group_id IS NOT NULL)"));

        entity.HasKey(x => x.Id);
        entity.HasIndex(x => new { x.RoleId, x.UserId })
            .IsUnique()
            .HasFilter("user_id IS NOT NULL");
        entity.HasIndex(x => new { x.RoleId, x.GroupId })
            .IsUnique()
            .HasFilter("group_id IS NOT NULL");
        entity.HasIndex(x => x.UserId);
        entity.HasIndex(x => x.GroupId);

        entity.HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.Group)
            .WithMany()
            .HasForeignKey(x => x.GroupId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}
