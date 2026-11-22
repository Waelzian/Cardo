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
                "ck_routes_protection",
                "protection IN ('bearer', 'public')");
            table.HasCheckConstraint(
                "ck_routes_path_type",
                "path_type IN ('exact', 'prefix')");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(500);
        entity.Property(x => x.Path).HasMaxLength(500).IsRequired();
        entity.Property(x => x.PathType).HasMaxLength(10).IsRequired();
        entity.Property(x => x.Protection).HasMaxLength(16).IsRequired();
        entity.Property(x => x.Hosts).HasColumnType("text[]");
        entity.Property(x => x.Methods).HasColumnType("text[]");
        entity.Property(x => x.RequiredScopes).HasColumnType("text[]");
        entity.Property(x => x.Plugins).HasColumnType("jsonb").IsRequired();

        entity.HasIndex(x => new { x.ApplicationId, x.Name }).IsUnique();
        entity.HasIndex(x => new { x.DeploymentId, x.Enabled });
        entity.HasIndex(x => x.UpstreamClusterId);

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

        entity.Property<uint>("xmin").IsRowVersion();
    }
}
