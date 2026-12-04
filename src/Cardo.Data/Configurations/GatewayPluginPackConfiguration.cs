using Cardo.Data.Entities;
using Cardo.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayPluginPackConfiguration : IEntityTypeConfiguration<GatewayPluginPack>
{
    public void Configure(EntityTypeBuilder<GatewayPluginPack> entity)
    {
        entity.ToTable("plugin_packs", "control", table =>
        {
            table.HasCheckConstraint(
                "ck_plugin_packs_source",
                "source IN ('manual', 'detected', 'builtin')");
            table.HasCheckConstraint(
                "ck_plugin_packs_status",
                "status IN ('active', 'disabled')");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(64).IsRequired();
        entity.Property(x => x.DisplayName).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Category).HasMaxLength(50);
        entity.Property(x => x.Description).HasMaxLength(1000);
        entity.Property(x => x.DocsUrl).HasMaxLength(500);
        entity.Property(x => x.Source).HasMaxLength(20).IsRequired();
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();

        entity.HasIndex(x => x.Name).IsUnique();
        entity.HasIndex(x => new { x.Status, x.DeletedAt });

        entity.HasMany(x => x.Versions)
            .WithOne(x => x.Pack)
            .HasForeignKey(x => x.PackId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.CurrentVersion)
            .WithMany()
            .HasForeignKey(x => x.CurrentVersionId)
            .OnDelete(DeleteBehavior.SetNull);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class GatewayPluginOverrideConfiguration : IEntityTypeConfiguration<GatewayPluginOverride>
{
    public void Configure(EntityTypeBuilder<GatewayPluginOverride> entity)
    {
        entity.ToTable("plugin_overrides", "gateway");
        entity.HasKey(x => new { x.DeploymentId, x.PluginName });
        entity.Property(x => x.PluginName).HasMaxLength(64).IsRequired();
        entity.Property(x => x.DisplayName).HasMaxLength(100);
        entity.Property(x => x.Category).HasMaxLength(50);
        entity.Property(x => x.Positions).HasColumnType("text[]");
        entity.Property(x => x.UiSchema).HasColumnType("jsonb");
        entity.Property(x => x.EncryptFields).HasColumnType("text[]").IsRequired();
        entity.Property(x => x.Notes).HasMaxLength(1000);

        entity.HasIndex(x => x.DeploymentId);

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class UnsafePluginRequestConfiguration : IEntityTypeConfiguration<UnsafePluginRequest>
{
    public void Configure(EntityTypeBuilder<UnsafePluginRequest> entity)
    {
        entity.ToTable("unsafe_plugin_requests", "gateway", table =>
            table.HasCheckConstraint(
                "ck_unsafe_plugin_requests_status",
                "status IN ('pending', 'approved', 'rejected', 'expired')"));

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.RequestedByName).HasMaxLength(CardoLimits.DisplayNameMaxLength);
        entity.Property(x => x.ApprovedByName).HasMaxLength(CardoLimits.DisplayNameMaxLength);
        entity.Property(x => x.Note).HasMaxLength(1000);

        entity.HasIndex(x => new { x.DeploymentId, x.Status });
        entity.HasIndex(x => x.RequestedAt);

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
