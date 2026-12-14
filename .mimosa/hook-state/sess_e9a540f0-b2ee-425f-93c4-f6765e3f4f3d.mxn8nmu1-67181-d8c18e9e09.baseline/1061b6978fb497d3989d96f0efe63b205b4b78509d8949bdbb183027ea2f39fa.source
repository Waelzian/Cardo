using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class ObservedResourceConfiguration : IEntityTypeConfiguration<ObservedResource>
{
    public void Configure(EntityTypeBuilder<ObservedResource> entity)
    {
        entity.ToTable("observed_resources", "gateway");
        entity.HasKey(x => new { x.DeploymentId, x.Kind, x.ResourceId });
        entity.Property(x => x.Kind).HasMaxLength(20).IsRequired();
        entity.Property(x => x.ResourceId).HasMaxLength(200).IsRequired();
        entity.Property(x => x.Body).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.Hash).HasMaxLength(64).IsRequired();
        entity.Property(x => x.ModifiedIndex);
    }
}

public sealed class DriftReportConfiguration : IEntityTypeConfiguration<DriftReport>
{
    public void Configure(EntityTypeBuilder<DriftReport> entity)
    {
        entity.ToTable("drift_reports", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.Summary).HasMaxLength(1000);
        entity.Property(x => x.Items).HasColumnType("jsonb").IsRequired();

        entity.HasIndex(x => x.DeploymentId).IsUnique().HasFilter("status = 'open'");
        entity.HasIndex(x => new { x.DeploymentId, x.Status });
    }
}

public sealed class ReconcileRunConfiguration : IEntityTypeConfiguration<ReconcileRun>
{
    public void Configure(EntityTypeBuilder<ReconcileRun> entity)
    {
        entity.ToTable("reconcile_runs", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.ErrorSummary).HasMaxLength(1000);
        entity.Property(x => x.Steps).HasColumnType("jsonb").IsRequired();

        entity.HasIndex(x => new { x.DeploymentId, x.StartedAt });
    }
}
