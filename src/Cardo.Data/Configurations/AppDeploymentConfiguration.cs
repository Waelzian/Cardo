using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class AppDeploymentConfiguration : IEntityTypeConfiguration<AppDeployment>
{
    public void Configure(EntityTypeBuilder<AppDeployment> entity)
    {
        entity.ToTable("deployments", "app", table =>
        {
            table.HasCheckConstraint(
                "ck_app_deployments_status",
                "status IN ('pending_approval', 'deploying', 'running', 'stopped', 'failed', 'removing', 'removed')");
            table.HasCheckConstraint(
                "ck_app_deployments_health",
                "health IN ('unknown', 'healthy', 'degraded', 'offline')");
            table.HasCheckConstraint(
                "ck_app_deployments_placement_mode",
                "placement_mode IN ('node', 'labels')");
        });

        entity.HasKey(x => x.Id).HasName("pk_app_deployments");
        entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
        entity.Property(x => x.PlacementMode).HasMaxLength(20).IsRequired();
        entity.Property(x => x.RuntimeKey).HasMaxLength(12).IsRequired();
        entity.Property(x => x.PlacementTags).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.Status).HasMaxLength(30).IsRequired();
        entity.Property(x => x.Health).HasMaxLength(20).IsRequired();
        entity.Property(x => x.LastCheckJson).HasColumnType("jsonb");
        entity.Property(x => x.CreatedByName).HasMaxLength(200);

        entity.HasIndex(x => new { x.EnvironmentId, x.Name })
            .IsUnique()
            .HasDatabaseName("ix_app_deployments_environment_name")
            .HasFilter("deleted_at IS NULL");
        entity.HasIndex(x => x.EnvironmentId)
            .HasDatabaseName("ix_app_deployments_environment_id");
        entity.HasIndex(x => x.NodeId)
            .HasDatabaseName("ix_app_deployments_node_id");
        entity.HasIndex(x => x.PackageId)
            .HasDatabaseName("ix_app_deployments_package_id");
        entity.HasIndex(x => x.Status)
            .HasDatabaseName("ix_app_deployments_status");
        entity.HasIndex(x => x.TargetRevisionId);
        entity.HasIndex(x => x.AppliedRevisionId);

        entity.HasOne<WorkspaceEnvironment>()
            .WithMany()
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(x => x.Package)
            .WithMany()
            .HasForeignKey(x => x.PackageId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(x => x.Node)
            .WithMany()
            .HasForeignKey(x => x.NodeId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class AppDeploymentRevisionConfiguration : IEntityTypeConfiguration<AppDeploymentRevision>
{
    public void Configure(EntityTypeBuilder<AppDeploymentRevision> entity)
    {
        entity.ToTable("deployment_revisions", "app", table =>
            table.HasCheckConstraint(
                "ck_app_deployment_revisions_reason",
                "reason IN ('install', 'upgrade', 'reconfigure', 'rollback')"));

        entity.HasKey(x => x.Id).HasName("pk_app_deployment_revisions");
        entity.Property(x => x.PlanTemplateJson).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.ConfigJson).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.SecretsCiphertext).IsRequired();
        entity.Property(x => x.ContentHash).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Reason).HasMaxLength(20).IsRequired();
        entity.Property(x => x.CreatedByName).HasMaxLength(200);

        entity.HasIndex(x => new { x.DeploymentId, x.Number })
            .IsUnique()
            .HasDatabaseName("ix_app_deployment_revisions_deployment_number");
        entity.HasIndex(x => x.PackageVersionId)
            .HasDatabaseName("ix_app_deployment_revisions_package_version_id");

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasOne(x => x.PackageVersion)
            .WithMany()
            .HasForeignKey(x => x.PackageVersionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class AppDeploymentOperationConfiguration
    : IEntityTypeConfiguration<AppDeploymentOperation>
{
    public void Configure(EntityTypeBuilder<AppDeploymentOperation> entity)
    {
        entity.ToTable("deployment_operations", "app", table =>
        {
            table.HasCheckConstraint(
                "ck_app_deployment_operations_action",
                "action IN ('install', 'upgrade', 'reconfigure', 'rollback', 'start', 'stop', 'remove', 'check')");
            table.HasCheckConstraint(
                "ck_app_deployment_operations_status",
                "status IN ('pending_approval', 'queued', 'running', 'succeeded', 'failed', 'rejected')");
        });

        entity.HasKey(x => x.Id).HasName("pk_app_deployment_operations");
        entity.Property(x => x.Action).HasMaxLength(20).IsRequired();
        entity.Property(x => x.Status).HasMaxLength(30).IsRequired();
        entity.Property(x => x.RequestedByName).HasMaxLength(200);
        entity.Property(x => x.ApprovedByName).HasMaxLength(200);
        entity.Property(x => x.Error).HasMaxLength(2000);
        entity.Property(x => x.PurgeVolumes).HasDefaultValue(false);

        // 同一部署同时只允许一个未结束操作；多实例下也由数据库兜底。
        entity.HasIndex(x => x.DeploymentId)
            .IsUnique()
            .HasDatabaseName("ix_app_deployment_operations_active")
            .HasFilter("status IN ('pending_approval', 'queued', 'running')");
        entity.HasIndex(x => new { x.Status, x.CreatedAt })
            .HasDatabaseName("ix_app_deployment_operations_status_created");
        entity.HasIndex(x => x.RevisionId);

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class AppDeploymentStepConfiguration : IEntityTypeConfiguration<AppDeploymentStep>
{
    public void Configure(EntityTypeBuilder<AppDeploymentStep> entity)
    {
        entity.ToTable("deployment_steps", "app");
        entity.HasKey(x => x.Id).HasName("pk_app_deployment_steps");
        entity.Property(x => x.Phase).HasMaxLength(40).IsRequired();
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.Message).HasMaxLength(2000);

        entity.HasIndex(x => new { x.OperationId, x.Sequence })
            .IsUnique()
            .HasDatabaseName("ix_app_deployment_steps_operation_sequence");

        entity.HasOne<AppDeploymentOperation>()
            .WithMany()
            .HasForeignKey(x => x.OperationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AppDeploymentPortConfiguration : IEntityTypeConfiguration<AppDeploymentPort>
{
    public void Configure(EntityTypeBuilder<AppDeploymentPort> entity)
    {
        entity.ToTable("deployment_ports", "app", table =>
            table.HasCheckConstraint(
                "ck_app_deployment_ports_protocol",
                "protocol IN ('tcp', 'udp')"));

        entity.HasKey(x => x.Id).HasName("pk_app_deployment_ports");
        entity.Property(x => x.Protocol).HasMaxLength(10).IsRequired();
        entity.Property(x => x.ContainerName).HasMaxLength(100).IsRequired();
        entity.Property(x => x.PortName).HasMaxLength(100).IsRequired();

        entity.HasIndex(x => new { x.NodeId, x.Protocol, x.HostPort })
            .IsUnique()
            .HasDatabaseName("ix_app_deployment_ports_node_protocol_port");
        entity.HasIndex(x => x.DeploymentId)
            .HasDatabaseName("ix_app_deployment_ports_deployment_id");

        entity.HasOne<AppDeployment>()
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
