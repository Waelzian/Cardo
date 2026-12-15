using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class PlatformAlertEventConfiguration : IEntityTypeConfiguration<PlatformAlertEvent>
{
    public void Configure(EntityTypeBuilder<PlatformAlertEvent> entity)
    {
        entity.ToTable("observability_alerts", "platform", table =>
        {
            table.HasCheckConstraint(
                "ck_platform_alert_events_state",
                "state IN ('firing', 'resolved')");
            table.HasCheckConstraint(
                "ck_platform_alert_events_severity",
                "severity IN ('info', 'warning', 'critical')");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Kind).HasMaxLength(64).IsRequired();
        entity.Property(x => x.SubjectType).HasMaxLength(32).IsRequired();
        entity.Property(x => x.SubjectId).HasMaxLength(128).IsRequired();
        entity.Property(x => x.SubjectName).HasMaxLength(200);
        entity.Property(x => x.Severity).HasMaxLength(16).IsRequired();
        entity.Property(x => x.State).HasMaxLength(16).IsRequired();
        entity.Property(x => x.Summary).HasMaxLength(500).IsRequired();
        entity.Property(x => x.Detail).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.NotifyError).HasMaxLength(500);

        entity.HasIndex(x => new { x.Kind, x.SubjectType, x.SubjectId })
            .IsUnique()
            .HasFilter("state = 'firing'");
        entity.HasIndex(x => new { x.State, x.Severity, x.StartedAt });
        entity.HasIndex(x => x.StartedAt);
    }
}

public sealed class GatewayMetricRollupConfiguration : IEntityTypeConfiguration<GatewayMetricRollup>
{
    public void Configure(EntityTypeBuilder<GatewayMetricRollup> entity)
    {
        entity.ToTable("metric_rollups", "gateway");
        entity.HasKey(x => new { x.DeploymentId, x.InstanceId, x.BucketAt });
        entity.Property(x => x.ReasonCounts).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.Error).HasMaxLength(500);

        entity.HasIndex(x => new { x.BucketAt, x.DeploymentId });
        entity.HasIndex(x => new { x.InstanceId, x.BucketAt });
    }
}
