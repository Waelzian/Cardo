using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayPluginInstallationConfiguration
    : IEntityTypeConfiguration<GatewayPluginInstallation>
{
    public void Configure(EntityTypeBuilder<GatewayPluginInstallation> entity)
    {
        entity.ToTable("plugin_installations", "gateway", table =>
        {
            table.HasCheckConstraint(
                "ck_plugin_installations_operation",
                "operation IN ('install', 'uninstall', 'rollback', 'verify')");
            table.HasCheckConstraint(
                "ck_plugin_installations_status",
                "status IN ('pending', 'running', 'installed', 'failed', 'rolling_back', 'rolled_back', 'removed', 'inconsistent')");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.PluginName).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Operation).HasMaxLength(20).IsRequired();
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.Error).HasMaxLength(2000);
        entity.Property(x => x.Note).HasMaxLength(1000);
        entity.Property(x => x.TargetInstanceIds).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.SkippedTargets).HasColumnType("jsonb").IsRequired();

        entity.HasIndex(x => new { x.DeploymentId, x.PluginName, x.RequestedAt });
        entity.HasIndex(x => new { x.Status, x.RequestedAt });

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.Pack)
            .WithMany()
            .HasForeignKey(x => x.PackId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(x => x.Version)
            .WithMany()
            .HasForeignKey(x => x.VersionId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(x => x.PreviousVersion)
            .WithMany()
            .HasForeignKey(x => x.PreviousVersionId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasMany(x => x.Steps)
            .WithOne(x => x.Installation)
            .HasForeignKey(x => x.InstallationId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class GatewayPluginInstallationStepConfiguration
    : IEntityTypeConfiguration<GatewayPluginInstallationStep>
{
    public void Configure(EntityTypeBuilder<GatewayPluginInstallationStep> entity)
    {
        entity.ToTable("plugin_installation_steps", "gateway", table =>
            table.HasCheckConstraint(
                "ck_plugin_installation_steps_status",
                "status IN ('pending', 'running', 'succeeded', 'failed', 'skipped')"));

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Stage).HasMaxLength(40).IsRequired();
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.Detail).HasColumnType("jsonb");
        entity.Property(x => x.Error).HasMaxLength(2000);

        entity.HasIndex(x => new { x.InstallationId, x.CreatedAt });
        entity.HasIndex(x => x.InstanceId);

        entity.HasOne(x => x.Installation)
            .WithMany(x => x.Steps)
            .HasForeignKey(x => x.InstallationId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.Agent)
            .WithMany()
            .HasForeignKey(x => x.AgentId)
            .OnDelete(DeleteBehavior.SetNull);

        entity.HasOne<GatewayInstance>()
            .WithMany()
            .HasForeignKey(x => x.InstanceId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
