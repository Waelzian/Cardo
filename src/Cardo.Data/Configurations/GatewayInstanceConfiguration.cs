using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayInstanceConfiguration : IEntityTypeConfiguration<GatewayInstance>
{
    public void Configure(EntityTypeBuilder<GatewayInstance> entity)
    {
        entity.ToTable("gateway_instances", "gateway", table =>
        {
            table.HasCheckConstraint(
                "ck_gateway_instances_role",
                "role IN ('primary', 'member')");
            table.HasCheckConstraint(
                "ck_gateway_instances_agent_mode",
                "agent_mode IN ('external', 'sidecar', 'none')");
            table.HasCheckConstraint(
                "ck_gateway_instances_health",
                "last_health_status IN ('unknown', 'healthy', 'unreachable', 'unauthorized', 'degraded', 'disabled')");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Role).HasMaxLength(20).IsRequired();
        entity.Property(x => x.AgentMode).HasMaxLength(20).IsRequired();
        entity.Property(x => x.RuntimeProvider).HasMaxLength(50);
        entity.Property(x => x.RuntimeResourceRef).HasMaxLength(200);
        entity.Property(x => x.RuntimeConfigHash).HasMaxLength(100);
        entity.Property(x => x.StreamPortRangeSource).HasMaxLength(20);
        entity.Property(x => x.ObservedPortMappings).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.RuntimeLimits).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.RuntimeValidationError).HasMaxLength(100);
        entity.Property(x => x.ApisixVersion).HasMaxLength(50);
        entity.Property(x => x.LastHealthStatus).HasMaxLength(20).IsRequired();
        entity.Property(x => x.LastHealthError).HasMaxLength(1000);

        entity.HasIndex(x => new { x.DeploymentId, x.Name })
            .IsUnique()
            .HasFilter("deleted_at IS NULL");
        entity.HasIndex(x => x.DeploymentId);
        entity.HasIndex(x => x.HostNodeId);
        entity.HasIndex(x => x.LastHealthStatus);

        entity.HasOne(x => x.Deployment)
            .WithMany(x => x.Instances)
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(x => x.HostNode)
            .WithMany()
            .HasForeignKey(x => x.HostNodeId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
