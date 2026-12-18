using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayReleaseConfiguration : IEntityTypeConfiguration<GatewayRelease>
{
    public void Configure(EntityTypeBuilder<GatewayRelease> entity)
    {
        entity.ToTable("releases", "gateway", table =>
        {
            table.HasCheckConstraint(
                "ck_releases_status",
                "status IN ('queued', 'applying', 'converged', 'rolled_back', 'blocked', 'inconsistent', 'cancelled')");
            table.HasCheckConstraint(
                "ck_releases_source",
                "source IN ('publish', 'rollback', 'acme', 'credential_sync')");
            table.HasCheckConstraint(
                "ck_releases_scope",
                "scope IN ('full', 'certificates', 'credentials')");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.Source).HasMaxLength(16).IsRequired();
        entity.Property(x => x.Scope).HasMaxLength(16).IsRequired();
        entity.Property(x => x.Diff).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.Validation).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.Note).HasMaxLength(500);
        entity.Property(x => x.FailureSummary).HasMaxLength(1000);
        entity.Property(x => x.ExecutorId).HasMaxLength(100);
        entity.Property(x => x.CreatedByName).HasMaxLength(128);

        // 同一部署只允许一个进行中的发布。
        entity.HasIndex(x => x.DeploymentId)
            .IsUnique()
            .HasFilter("status IN ('queued', 'applying')");
        entity.HasIndex(x => new { x.DeploymentId, x.CreatedAt });
        entity.HasIndex(x => new { x.Status, x.CreatedAt });
        entity.HasIndex(x => x.RetryOf);
        entity.HasIndex(x => x.ScopeEnvironmentId);

        entity.HasOne<WorkspaceEnvironment>()
            .WithMany()
            .HasForeignKey(x => x.ScopeEnvironmentId)
            .OnDelete(DeleteBehavior.SetNull);

        entity.HasOne(x => x.Snapshot)
            .WithMany()
            .HasForeignKey(x => x.SnapshotId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasMany(x => x.Steps)
            .WithOne(x => x.Release)
            .HasForeignKey(x => x.ReleaseId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ReleaseStepConfiguration : IEntityTypeConfiguration<ReleaseStep>
{
    public void Configure(EntityTypeBuilder<ReleaseStep> entity)
    {
        entity.ToTable("release_steps", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Phase).HasMaxLength(20).IsRequired();
        entity.Property(x => x.Action).HasMaxLength(20).IsRequired();
        entity.Property(x => x.Kind).HasMaxLength(20);
        entity.Property(x => x.ResourceId).HasMaxLength(200);
        entity.Property(x => x.Before).HasColumnType("jsonb");
        entity.Property(x => x.After).HasColumnType("jsonb");
        entity.Property(x => x.BeforeHash).HasMaxLength(64);
        entity.Property(x => x.AfterHash).HasMaxLength(64);
        entity.Property(x => x.BeforeSecrets);
        entity.Property(x => x.AfterSecrets);
        entity.Property(x => x.Error).HasMaxLength(1000);
        entity.Property(x => x.CompensationStatus).HasMaxLength(20);

        entity.HasIndex(x => new { x.ReleaseId, x.Sequence });
    }
}
