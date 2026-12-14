using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class ConfigSnapshotConfiguration : IEntityTypeConfiguration<ConfigSnapshot>
{
    public void Configure(EntityTypeBuilder<ConfigSnapshot> entity)
    {
        entity.ToTable("config_snapshots", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Source).HasMaxLength(16).IsRequired();
        entity.Property(x => x.Hash).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Baseline).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.RoutePolicies).HasColumnType("jsonb").IsRequired();

        entity.HasIndex(x => new { x.DeploymentId, x.Version }).IsUnique();
        entity.HasIndex(x => x.DeploymentId);

        entity.HasMany(x => x.Resources)
            .WithOne(x => x.Snapshot)
            .HasForeignKey(x => x.SnapshotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class SnapshotResourceConfiguration : IEntityTypeConfiguration<SnapshotResource>
{
    public void Configure(EntityTypeBuilder<SnapshotResource> entity)
    {
        entity.ToTable("snapshot_resources", "gateway");
        entity.HasKey(x => new { x.SnapshotId, x.Kind, x.ResourceId });
        entity.Property(x => x.Kind).HasMaxLength(20).IsRequired();
        entity.Property(x => x.ResourceId).HasMaxLength(200).IsRequired();
        entity.Property(x => x.Body).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.Hash).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Dependencies).HasColumnType("jsonb").IsRequired();
    }
}
