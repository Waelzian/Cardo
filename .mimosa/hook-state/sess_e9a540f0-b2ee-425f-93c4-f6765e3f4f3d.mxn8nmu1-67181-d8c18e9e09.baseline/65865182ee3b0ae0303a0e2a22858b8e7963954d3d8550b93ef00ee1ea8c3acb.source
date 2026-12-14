using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayResourcePatchConfiguration : IEntityTypeConfiguration<GatewayResourcePatch>
{
    public void Configure(EntityTypeBuilder<GatewayResourcePatch> entity)
    {
        entity.ToTable("resource_patches", "gateway");
        entity.HasKey(x => new { x.DeploymentId, x.Kind, x.ResourceId });
        entity.Property(x => x.Kind).HasMaxLength(32).IsRequired();
        entity.Property(x => x.ResourceId).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Patch).HasColumnType("jsonb").IsRequired();

        entity.HasIndex(x => x.DeploymentId);

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class GatewayNativeResourceConfiguration : IEntityTypeConfiguration<GatewayNativeResource>
{
    public void Configure(EntityTypeBuilder<GatewayNativeResource> entity)
    {
        entity.ToTable("native_resources", "gateway", table =>
        {
            table.HasCheckConstraint(
                "ck_native_resources_kind",
                "kind IN ('service', 'plugin_config', 'proto')");
            table.HasCheckConstraint(
                "ck_native_resources_source",
                "source IN ('manual', 'imported')");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Kind).HasMaxLength(32).IsRequired();
        entity.Property(x => x.ResourceId).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Source).HasMaxLength(20).IsRequired();
        entity.Property(x => x.Body).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.Hash).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Dependencies).HasColumnType("jsonb").IsRequired();

        entity.HasIndex(x => new { x.DeploymentId, x.Kind, x.ResourceId }).IsUnique();

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasMany(x => x.Secrets)
            .WithOne(x => x.Resource)
            .HasForeignKey(x => x.NativeResourceId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class GatewayNativeResourceSecretConfiguration : IEntityTypeConfiguration<GatewayNativeResourceSecret>
{
    public void Configure(EntityTypeBuilder<GatewayNativeResourceSecret> entity)
    {
        entity.ToTable("native_resource_secrets", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.FieldPath).HasMaxLength(500).IsRequired();
        entity.Property(x => x.Ciphertext).IsRequired();

        entity.HasIndex(x => new { x.NativeResourceId, x.FieldPath }).IsUnique();
    }
}
