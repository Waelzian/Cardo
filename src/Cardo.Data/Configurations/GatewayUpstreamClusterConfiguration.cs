using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayUpstreamClusterConfiguration : IEntityTypeConfiguration<GatewayUpstreamCluster>
{
    public void Configure(EntityTypeBuilder<GatewayUpstreamCluster> entity)
    {
        entity.ToTable("upstream_clusters", "gateway", table =>
            table.HasCheckConstraint(
                "ck_upstream_clusters_lb_type",
                "lb_type IN ('roundrobin', 'least_conn')"));

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(500);
        entity.Property(x => x.Scheme).HasMaxLength(10).IsRequired();
        entity.Property(x => x.LbType).HasMaxLength(20).IsRequired();
        entity.Property(x => x.PassHost).HasMaxLength(20).IsRequired();
        entity.Property(x => x.UpstreamHost).HasMaxLength(255);
        entity.Property(x => x.HealthCheckPath).HasMaxLength(255).IsRequired();
        entity.Property(x => x.ConnectTimeout).HasPrecision(6, 3);
        entity.Property(x => x.SendTimeout).HasPrecision(6, 3);
        entity.Property(x => x.ReadTimeout).HasPrecision(6, 3);

        entity.HasIndex(x => new { x.DeploymentId, x.Name }).IsUnique();
        entity.HasIndex(x => x.DeploymentId);

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasMany(x => x.Destinations)
            .WithOne(x => x.Cluster)
            .HasForeignKey(x => x.ClusterId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class GatewayDestinationConfiguration : IEntityTypeConfiguration<GatewayDestination>
{
    public void Configure(EntityTypeBuilder<GatewayDestination> entity)
    {
        entity.ToTable("destinations", "gateway", table =>
        {
            table.HasCheckConstraint("ck_destinations_port", "port BETWEEN 1 AND 65535");
            table.HasCheckConstraint("ck_destinations_weight", "weight BETWEEN 1 AND 1000");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Host).HasMaxLength(255).IsRequired();
        entity.HasIndex(x => new { x.ClusterId, x.Host, x.Port }).IsUnique();
        entity.Property<uint>("xmin").IsRowVersion();
    }
}
