using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class AlertRuleConfiguration : IEntityTypeConfiguration<AlertRule>
{
    public void Configure(EntityTypeBuilder<AlertRule> entity)
    {
        entity.ToTable("alert_rules", "platform", table =>
        {
            table.HasCheckConstraint(
                "ck_alert_rules_comparator",
                "comparator IN ('gt', 'ge', 'lt', 'le')");
            table.HasCheckConstraint(
                "ck_alert_rules_scope",
                "scope_mode IN ('all', 'server', 'tag')");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Metric).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Comparator).HasMaxLength(4).IsRequired();
        entity.Property(x => x.ScopeMode).HasMaxLength(16).IsRequired();
        entity.Property(x => x.ScopeValue).HasMaxLength(255);
        entity.Property(x => x.EmailRecipients).HasMaxLength(1000);
        entity.Property(x => x.WebhookUrl).HasMaxLength(2048);
        entity.Property(x => x.CreatedByName).HasMaxLength(128);

        entity.HasIndex(x => x.EnvironmentId);
        entity.HasIndex(x => x.Enabled);

        entity.HasOne<WorkspaceEnvironment>()
            .WithMany()
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class AlertEventConfiguration : IEntityTypeConfiguration<AlertEvent>
{
    public void Configure(EntityTypeBuilder<AlertEvent> entity)
    {
        entity.ToTable("alert_events", "platform", table =>
            table.HasCheckConstraint(
                "ck_alert_events_state",
                "state IN ('firing', 'resolved')"));

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Metric).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Comparator).HasMaxLength(4).IsRequired();
        entity.Property(x => x.State).HasMaxLength(16).IsRequired();
        entity.Property(x => x.NotifyError).HasMaxLength(512);

        entity.HasIndex(x => x.EnvironmentId);
        entity.HasIndex(x => new { x.StartedAt, x.Id })
            .HasDatabaseName("ix_alert_events_started_at_id")
            .IsDescending(true, true);
        entity.HasIndex(x => new { x.RuleId, x.ServerId })
            .HasDatabaseName("ix_alert_events_open")
            .IsUnique()
            .HasFilter("resolved_at IS NULL");

        entity.HasOne<WorkspaceEnvironment>()
            .WithMany()
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(x => x.Rule)
            .WithMany()
            .HasForeignKey(x => x.RuleId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.Server)
            .WithMany()
            .HasForeignKey(x => x.ServerId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
