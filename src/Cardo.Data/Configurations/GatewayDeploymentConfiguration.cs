using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayDeploymentConfiguration : IEntityTypeConfiguration<GatewayDeployment>
{
    public void Configure(EntityTypeBuilder<GatewayDeployment> entity)
    {
        entity.ToTable("gateway_deployments", "control", table =>
        {
            table.HasCheckConstraint(
                "ck_gateway_deployments_health",
                "last_health_status IN ('unknown', 'healthy', 'degraded', 'unreachable', 'unauthorized')");
            table.HasCheckConstraint(
                "ck_gateway_deployments_identity_mode",
                "identity_mode IN ('cardo', 'native', 'hybrid')");
            table.HasCheckConstraint(
                "ck_gateway_deployments_kind",
                "kind IN ('managed', 'external')");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Kind).HasMaxLength(20).IsRequired().HasDefaultValue(GatewayKinds.Managed);
        entity.Property(x => x.CertificatePushEnabled).HasDefaultValue(true);
        entity.Property(x => x.CardoAuthVersion).HasMaxLength(50);
        entity.Property(x => x.AdminUrl).HasMaxLength(500).IsRequired();
        entity.Property(x => x.DataPlaneUrl).HasMaxLength(500);
        entity.Property(x => x.RegionLabel).HasMaxLength(100);
        entity.Property(x => x.ApisixVersion).HasMaxLength(50);
        entity.Property(x => x.PluginInventoryHash).HasMaxLength(64);
        entity.Property(x => x.PluginCatalogHash).HasMaxLength(64);
        entity.Property(x => x.StreamProbeError).HasMaxLength(500);
        entity.Property(x => x.LastHealthStatus).HasMaxLength(20).IsRequired();
        entity.Property(x => x.LastHealthError).HasMaxLength(500);
        entity.Property(x => x.IdentityMode).HasMaxLength(20).IsRequired();
        entity.Property(x => x.AutoReconcileEnabled).HasDefaultValue(false);
        entity.Property(x => x.AutoReconcileCooldownMinutes).HasDefaultValue(10);

        entity.HasIndex(x => x.Name)
            .IsUnique()
            .HasFilter("deleted_at IS NULL");
        // Admin URL 的唯一性已迁移到 gateway_endpoints（role=admin）：
        // 一个部署可以有多个实例，但同一个 Admin 端点只能属于一个部署。
        entity.HasIndex(x => x.AdminUrl);
        entity.HasIndex(x => x.SortOrder);
        entity.HasIndex(x => x.DeletedAt);
        entity.HasIndex(x => x.HostNodeId);

        // 一个来源应用部署只能对应一个未删除的网关；软删除后允许重新登记。
        entity.HasIndex(x => x.SourceAppDeploymentId, "ux_gateway_deployments_source_app_deployment_id")
            .IsUnique()
            .HasDatabaseName("ux_gateway_deployments_source_app_deployment_id")
            .HasFilter("deleted_at IS NULL AND source_app_deployment_id IS NOT NULL");
        entity.HasIndex(x => x.SourceAppDeploymentId, "ix_gateway_deployments_source_app_deployment_id")
            .HasDatabaseName("ix_gateway_deployments_source_app_deployment_id");

        entity.HasOne(x => x.HostNode)
            .WithMany()
            .HasForeignKey(x => x.HostNodeId)
            .OnDelete(DeleteBehavior.SetNull);

        entity.HasOne(x => x.Credential)
            .WithOne(x => x.Deployment)
            .HasForeignKey<DeploymentCredential>(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class DeploymentCredentialConfiguration : IEntityTypeConfiguration<DeploymentCredential>
{
    public void Configure(EntityTypeBuilder<DeploymentCredential> entity)
    {
        entity.ToTable("deployment_credentials", "control");
        entity.HasKey(x => x.DeploymentId);
        entity.Property(x => x.AdminKeyCiphertext).IsRequired();
        entity.Property(x => x.ViewerKeyCiphertext).IsRequired();
        entity.Property(x => x.AdminKeyFingerprint).HasMaxLength(16).IsRequired();
        entity.Property(x => x.ViewerKeyFingerprint).HasMaxLength(16).IsRequired();
        entity.Property(x => x.PreviousAdminKeyFingerprint).HasMaxLength(16);
        entity.Property(x => x.PreviousViewerKeyFingerprint).HasMaxLength(16);
    }
}
