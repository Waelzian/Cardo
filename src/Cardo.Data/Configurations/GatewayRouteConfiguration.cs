using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayRouteConfiguration : IEntityTypeConfiguration<GatewayRoute>
{
    public void Configure(EntityTypeBuilder<GatewayRoute> entity)
    {
        entity.ToTable("routes", "gateway", table =>
        {
            table.HasCheckConstraint(
                "ck_routes_kind",
                "kind IN ('http', 'stream')");
            table.HasCheckConstraint(
                "ck_routes_protection",
                "protection IN ('bearer', 'anonymous', 'api_key', 'native')");
            table.HasCheckConstraint(
                "ck_routes_stream_protection",
                "kind <> 'stream' OR protection = 'anonymous'");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Kind).HasMaxLength(10).IsRequired();
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(500);
        entity.Property(x => x.Protection).HasMaxLength(16).IsRequired();
        entity.Property(x => x.SourceType).HasMaxLength(32);
        entity.Property(x => x.SourceId).HasMaxLength(64);
        entity.Property(x => x.Hosts).HasColumnType("text[]");
        entity.Property(x => x.Paths).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.Vars).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.RemoteAddrs).HasColumnType("text[]");
        entity.Property(x => x.Methods).HasColumnType("text[]");
        entity.Property(x => x.MethodScopes).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.TrafficSplit).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.ServerAddr).HasMaxLength(64);
        entity.Property(x => x.RemoteAddr).HasMaxLength(64);
        entity.Property(x => x.Sni).HasMaxLength(253);
        entity.Property(x => x.Snis).HasColumnType("text[]");
        entity.Property(x => x.Plugins).HasColumnType("jsonb").IsRequired();

        entity.HasIndex(x => x.EnvironmentId);
        entity.HasIndex(x => new { x.ApplicationId, x.Name }).IsUnique();
        entity.HasIndex(x => new { x.DeploymentId, x.Enabled });
        entity.HasIndex(x => x.UpstreamClusterId);
        entity.HasIndex(x => new { x.SourceType, x.SourceId })
            .HasDatabaseName("ix_gateway_routes_source");

        entity.HasOne<WorkspaceEnvironment>()
            .WithMany()
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.Application)
            .WithMany(x => x.Routes)
            .HasForeignKey(x => x.ApplicationId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(x => x.UpstreamCluster)
            .WithMany()
            .HasForeignKey(x => x.UpstreamClusterId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasMany(x => x.ConsumerBindings)
            .WithOne(x => x.Route)
            .HasForeignKey(x => x.RouteId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class GatewayRouteConsumerBindingConfiguration
    : IEntityTypeConfiguration<GatewayRouteConsumerBinding>
{
    public void Configure(EntityTypeBuilder<GatewayRouteConsumerBinding> entity)
    {
        entity.ToTable("route_consumer_bindings", "gateway", table =>
            table.HasCheckConstraint(
                "ck_route_consumer_bindings_target",
                "(consumer_id IS NOT NULL AND consumer_group_id IS NULL)"
                + " OR (consumer_id IS NULL AND consumer_group_id IS NOT NULL)"));

        entity.HasKey(x => x.Id);
        entity.HasIndex(x => new { x.RouteId, x.ConsumerId }).IsUnique();
        entity.HasIndex(x => new { x.RouteId, x.ConsumerGroupId }).IsUnique();

        entity.HasOne(x => x.Consumer)
            .WithMany()
            .HasForeignKey(x => x.ConsumerId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(x => x.ConsumerGroup)
            .WithMany()
            .HasForeignKey(x => x.ConsumerGroupId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
