using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> entity)
    {
        entity.ToTable("projects", "platform");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Slug).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(500);
        entity.HasIndex(x => x.Slug).IsUnique();

        entity.HasMany(x => x.Environments)
            .WithOne(x => x.Project)
            .HasForeignKey(x => x.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class WorkspaceEnvironmentConfiguration : IEntityTypeConfiguration<WorkspaceEnvironment>
{
    public void Configure(EntityTypeBuilder<WorkspaceEnvironment> entity)
    {
        entity.ToTable("environments", "platform", table =>
            table.HasCheckConstraint(
                "ck_environments_tier",
                "tier IN ('development', 'staging', 'production')"));

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Slug).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Tier).HasMaxLength(16).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(500);
        entity.Property(x => x.RequireApprovalForDeploy).HasDefaultValue(false);
        entity.Property(x => x.RequireMfaForRelease).HasDefaultValue(false);
        entity.HasIndex(x => new { x.ProjectId, x.Slug }).IsUnique();

        entity.HasMany(x => x.Memberships)
            .WithOne(x => x.Environment)
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class EnvironmentMembershipConfiguration : IEntityTypeConfiguration<EnvironmentMembership>
{
    public void Configure(EntityTypeBuilder<EnvironmentMembership> entity)
    {
        entity.ToTable("environment_memberships", "platform", table =>
            table.HasCheckConstraint(
                "ck_environment_memberships_role",
                "role IN ('admin', 'operator', 'viewer')"));

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Role).HasMaxLength(16).IsRequired();
        entity.HasIndex(x => new { x.EnvironmentId, x.UserId }).IsUnique();
        entity.HasIndex(x => x.UserId);
    }
}
