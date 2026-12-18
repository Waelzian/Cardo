using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayRoutePolicyConfiguration : IEntityTypeConfiguration<GatewayRoutePolicy>
{
    public void Configure(EntityTypeBuilder<GatewayRoutePolicy> entity)
    {
        entity.ToTable("route_policies", "gateway");
        entity.HasKey(x => x.RouteId);
        entity.Property(x => x.RouteId).HasMaxLength(128);
        entity.Property(x => x.Protection).HasMaxLength(16).IsRequired();
        entity.Property(x => x.ResourceIdentifier).HasMaxLength(512);
        entity.Property(x => x.MethodScopes).HasColumnType("jsonb").IsRequired();
        entity.HasIndex(x => x.EnvironmentId);
        entity.HasIndex(x => x.Enabled);
        entity.HasIndex(x => x.DeploymentId);

        entity.HasOne<WorkspaceEnvironment>()
            .WithMany()
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
