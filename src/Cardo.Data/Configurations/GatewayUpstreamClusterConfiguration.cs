using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayUpstreamClusterConfiguration : IEntityTypeConfiguration<GatewayUpstreamCluster>
{
    public void Configure(EntityTypeBuilder<GatewayUpstreamCluster> entity)
    {
        entity.ToTable("upstream_clusters", "gateway", table =>
        {
            table.HasCheckConstraint(
                "ck_upstream_clusters_lb_type",
                "lb_type IN ('roundrobin', 'least_conn', 'chash', 'ewma')");
            table.HasCheckConstraint(
                "ck_upstream_clusters_scheme",
                "scheme IN ('http', 'https', 'grpc', 'grpcs', 'ws', 'wss', 'kafka', 'tcp', 'udp', 'tls')");
            table.HasCheckConstraint(
                "ck_upstream_clusters_hash_on",
                "hash_on IS NULL OR hash_on IN ('vars', 'header', 'cookie', 'consumer')");
            table.HasCheckConstraint(
                "ck_upstream_clusters_health_type",
                "health_check_type IN ('http', 'https', 'tcp')");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(500);
        entity.Property(x => x.Scheme).HasMaxLength(10).IsRequired();
        entity.Property(x => x.LbType).HasMaxLength(20).IsRequired();
        entity.Property(x => x.HashOn).HasMaxLength(20);
        entity.Property(x => x.HashKey).HasMaxLength(255);
        entity.Property(x => x.PassHost).HasMaxLength(20).IsRequired();
        entity.Property(x => x.UpstreamHost).HasMaxLength(255);
        entity.Property(x => x.HealthCheckType).HasMaxLength(10).IsRequired();
        entity.Property(x => x.HealthCheckPath).HasMaxLength(255).IsRequired();
        entity.Property(x => x.ConnectTimeout).HasPrecision(6, 3);
        entity.Property(x => x.SendTimeout).HasPrecision(6, 3);
        entity.Property(x => x.ReadTimeout).HasPrecision(6, 3);
        entity.Property(x => x.RetryTimeout).HasPrecision(6, 3);
        entity.Property(x => x.KeepalivePoolIdleTimeout).HasPrecision(6, 3);
        entity.Property(x => x.PassiveHealthyHttpStatuses).HasColumnType("integer[]");
        entity.Property(x => x.PassiveUnhealthyHttpStatuses).HasColumnType("integer[]");
        entity.Property(x => x.TlsCaCerts);

        entity.HasIndex(x => new { x.EnvironmentId, x.DeploymentId, x.Name }).IsUnique();
        entity.HasIndex(x => x.EnvironmentId);
        entity.HasIndex(x => x.DeploymentId);
        entity.HasIndex(x => x.TlsClientCertBindingId);

        entity.HasOne<WorkspaceEnvironment>()
            .WithMany()
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.TlsClientCertificateBinding)
            .WithMany()
            .HasForeignKey(x => x.TlsClientCertBindingId)
            .OnDelete(DeleteBehavior.Restrict);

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
        entity.HasIndex(x => x.EnvironmentId);
        entity.HasIndex(x => new { x.ClusterId, x.Host, x.Port }).IsUnique();

        entity.HasOne<WorkspaceEnvironment>()
            .WithMany()
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}
