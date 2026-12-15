using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayEndpointConfiguration : IEntityTypeConfiguration<GatewayEndpoint>
{
    public void Configure(EntityTypeBuilder<GatewayEndpoint> entity)
    {
        entity.ToTable("gateway_endpoints", "gateway", table =>
        {
            table.HasCheckConstraint(
                "ck_gateway_endpoints_role",
                "role IN ('admin', 'metrics', 'http', 'https', 'tcp', 'udp')");
            table.HasCheckConstraint(
                "ck_gateway_endpoints_scheme",
                "scheme IN ('http', 'https', 'tcp', 'udp')");
            table.HasCheckConstraint(
                "ck_gateway_endpoints_scope",
                "scope IN ('loopback', 'internal', 'public')");
            table.HasCheckConstraint(
                "ck_gateway_endpoints_source",
                "source IN ('declared', 'observed', 'legacy')");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Role).HasMaxLength(20).IsRequired();
        entity.Property(x => x.Scheme).HasMaxLength(10).IsRequired();
        entity.Property(x => x.Host).HasMaxLength(300).IsRequired();
        entity.Property(x => x.Path).HasMaxLength(500).IsRequired();
        entity.Property(x => x.Scope).HasMaxLength(20).IsRequired();
        entity.Property(x => x.Source).HasMaxLength(20).IsRequired();

        // 实例内端点唯一；Admin 端点全局唯一，防止两个部署管理同一套 APISIX。
        entity.HasIndex(x => new { x.InstanceId, x.Role, x.Scheme, x.Host, x.Port, x.Path })
            .IsUnique()
            .HasFilter("deleted_at IS NULL");
        entity.HasIndex(x => new { x.Scheme, x.Host, x.Port, x.Path })
            .IsUnique()
            .HasFilter("role = 'admin' AND deleted_at IS NULL");
        entity.HasIndex(x => new { x.DeploymentId, x.Role });
        entity.HasIndex(x => x.InstanceId);

        entity.HasOne(x => x.Instance)
            .WithMany(x => x.Endpoints)
            .HasForeignKey(x => x.InstanceId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
