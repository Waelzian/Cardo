using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class DriftDispositionConfiguration : IEntityTypeConfiguration<DriftDisposition>
{
    public void Configure(EntityTypeBuilder<DriftDisposition> entity)
    {
        entity.ToTable("drift_dispositions", "gateway", table =>
        {
            table.HasCheckConstraint(
                "ck_drift_dispositions_action",
                "action IN ('accept', 'ignore')");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Kind).HasMaxLength(20).IsRequired();
        entity.Property(x => x.ResourceId).HasMaxLength(200).IsRequired();
        entity.Property(x => x.ItemType).HasMaxLength(20).IsRequired();
        entity.Property(x => x.ObservedHash).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Action).HasMaxLength(10).IsRequired();
        entity.Property(x => x.Note).HasMaxLength(500);
        entity.Property(x => x.CreatedByName).HasMaxLength(128);

        entity.HasIndex(x => new { x.DeploymentId, x.Kind, x.ResourceId, x.ObservedHash, x.Action })
            .IsUnique()
            .HasFilter("revoked_at IS NULL");
        entity.HasIndex(x => new { x.DeploymentId, x.ExpiresAt });

        entity.HasOne<GatewayDeployment>()
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class DeploymentCapabilityConfiguration : IEntityTypeConfiguration<DeploymentCapability>
{
    public void Configure(EntityTypeBuilder<DeploymentCapability> entity)
    {
        entity.ToTable("deployment_capabilities", "gateway");
        entity.HasKey(x => x.DeploymentId);
        entity.Property(x => x.ApisixVersion).HasMaxLength(50);
        entity.Property(x => x.HttpPlugins).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.StreamPlugins).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.Warnings).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.CatalogHash).HasMaxLength(64);

        entity.HasOne<GatewayDeployment>()
            .WithOne()
            .HasForeignKey<DeploymentCapability>(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
