using Mc609.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mc609.Data.Configurations;

public sealed class GatewayApplicationConfiguration : IEntityTypeConfiguration<GatewayApplication>
{
    public void Configure(EntityTypeBuilder<GatewayApplication> entity)
    {
        entity.ToTable("applications", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(64).IsRequired();
        entity.Property(x => x.DisplayName).HasMaxLength(128).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(512);
        entity.Property(x => x.Enabled).HasDefaultValue(true);
        entity.HasIndex(x => x.Name).IsUnique();

        entity.HasMany(x => x.Routes)
            .WithOne(x => x.Application)
            .HasForeignKey(x => x.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class GatewayClusterConfiguration : IEntityTypeConfiguration<GatewayCluster>
{
    public void Configure(EntityTypeBuilder<GatewayCluster> entity)
    {
        entity.ToTable("clusters", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(64).IsRequired();
        entity.Property(x => x.DisplayName).HasMaxLength(128).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(512);
        entity.Property(x => x.Enabled).HasDefaultValue(true);
        entity.Property(x => x.YarpJson)
            .HasColumnName("yarp")
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'{}'::jsonb")
            .IsRequired();
        entity.HasIndex(x => x.Name).IsUnique();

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
        entity.ToTable("destinations", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Address).HasMaxLength(512).IsRequired();
        entity.Property(x => x.Host).HasMaxLength(253);
        entity.Property(x => x.MetadataJson)
            .HasColumnName("metadata")
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'{}'::jsonb")
            .IsRequired();
        entity.Property(x => x.Enabled).HasDefaultValue(true);
        entity.HasIndex(x => new { x.ClusterId, x.Name }).IsUnique();

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class GatewayRouteConfiguration : IEntityTypeConfiguration<GatewayRoute>
{
    public void Configure(EntityTypeBuilder<GatewayRoute> entity)
    {
        entity.ToTable("routes", "gateway", table =>
        {
            table.HasCheckConstraint(
                "ck_gateway_routes_protection",
                "protection in ('bearer','session','public')");
            table.HasCheckConstraint(
                "ck_gateway_routes_resource",
                "(protection = 'bearer') = (resource_identifier is not null)");
            table.HasCheckConstraint(
                "ck_gateway_routes_scopes",
                "protection = 'bearer' or cardinality(required_scopes) = 0");
            table.HasCheckConstraint(
                "ck_gateway_routes_match",
                "cardinality(hosts) > 0 or path_prefix is not null or path_pattern is not null");
            table.HasCheckConstraint(
                "ck_gateway_routes_strip_prefix",
                "strip_prefix = false or path_prefix is not null");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(64).IsRequired();
        entity.Property(x => x.DisplayName).HasMaxLength(128).IsRequired();
        entity.Property(x => x.Protection).HasMaxLength(16).IsRequired();
        entity.Property(x => x.ResourceIdentifier).HasMaxLength(512);
        entity.Property(x => x.RequiredScopes).HasColumnType("text[]").HasDefaultValueSql("'{}'::text[]");
        entity.Property(x => x.Hosts).HasColumnType("text[]").HasDefaultValueSql("'{}'::text[]");
        entity.Property(x => x.Methods).HasColumnType("text[]").HasDefaultValueSql("'{}'::text[]");
        entity.Property(x => x.PathPrefix).HasMaxLength(512);
        entity.Property(x => x.PathPattern).HasMaxLength(512);
        entity.Property(x => x.StripAuthorization).HasDefaultValue(true);
        entity.Property(x => x.StripPrefix).HasDefaultValue(true);
        entity.Property(x => x.Order).HasDefaultValue(0);
        entity.Property(x => x.Enabled).HasDefaultValue(true);
        entity.Property(x => x.YarpJson)
            .HasColumnName("yarp")
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'{}'::jsonb")
            .IsRequired();

        entity.HasIndex(x => x.Name).IsUnique();
        entity.HasIndex(x => x.ApplicationId);
        entity.HasIndex(x => x.ClusterId);
        entity.HasIndex(x => x.ResourceIdentifier);

        entity.HasOne(x => x.Cluster)
            .WithMany(x => x.Routes)
            .HasForeignKey(x => x.ClusterId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class GatewayConfigSnapshotConfiguration : IEntityTypeConfiguration<GatewayConfigSnapshot>
{
    public void Configure(EntityTypeBuilder<GatewayConfigSnapshot> entity)
    {
        entity.ToTable("config_snapshots", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Version).UseIdentityAlwaysColumn();
        entity.HasIndex(x => x.Version).IsUnique();
        entity.HasIndex(x => x.CreatedAt);
        entity.Property(x => x.SchemaVersion).IsRequired();
        entity.Property(x => x.YarpVersion).HasMaxLength(32).IsRequired();
        entity.Property(x => x.Payload).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.Hash).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Source).HasMaxLength(16).IsRequired();
        entity.Property(x => x.Note).HasMaxLength(256);
    }
}

public sealed class GatewayPublishedPointerConfiguration : IEntityTypeConfiguration<GatewayPublishedPointer>
{
    public void Configure(EntityTypeBuilder<GatewayPublishedPointer> entity)
    {
        entity.ToTable("published_pointer", "gateway", table =>
            table.HasCheckConstraint("ck_gateway_pointer_single_row", "id = 1"));

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.Property(x => x.Version).IsRequired();

        entity.HasOne<GatewayConfigSnapshot>()
            .WithMany()
            .HasForeignKey(x => x.SnapshotId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
