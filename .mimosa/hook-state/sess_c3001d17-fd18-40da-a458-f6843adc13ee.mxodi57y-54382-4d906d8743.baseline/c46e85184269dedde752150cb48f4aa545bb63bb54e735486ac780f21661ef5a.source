using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayPluginPackVersionConfiguration : IEntityTypeConfiguration<GatewayPluginPackVersion>
{
    public void Configure(EntityTypeBuilder<GatewayPluginPackVersion> entity)
    {
        entity.ToTable("plugin_pack_versions", "control", table =>
        {
            table.HasCheckConstraint(
                "ck_plugin_pack_versions_status",
                "status IN ('uploaded', 'approved', 'revoked')");
            table.HasCheckConstraint(
                "ck_plugin_pack_versions_signature_status",
                "signature_status IN ('unsigned', 'valid')");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Version).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Manifest).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.ArchiveCiphertext).HasColumnType("bytea");
        entity.Property(x => x.ArchiveSha256).HasMaxLength(64);
        entity.Property(x => x.Signature).HasMaxLength(1024);
        entity.Property(x => x.SigningKeyId).HasMaxLength(100);
        entity.Property(x => x.SignatureStatus).HasMaxLength(20).IsRequired();
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();

        entity.HasIndex(x => new { x.PackId, x.Version }).IsUnique();
        entity.HasIndex(x => x.Status);
        entity.HasIndex(x => x.UploadedAt);

        entity.HasOne(x => x.Pack)
            .WithMany(x => x.Versions)
            .HasForeignKey(x => x.PackId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class GatewayPluginSigningKeyConfiguration : IEntityTypeConfiguration<GatewayPluginSigningKey>
{
    public void Configure(EntityTypeBuilder<GatewayPluginSigningKey> entity)
    {
        entity.ToTable("plugin_signing_keys", "control", table =>
            table.HasCheckConstraint(
                "ck_plugin_signing_keys_algorithm",
                "algorithm = 'ed25519'"));

        entity.HasKey(x => x.Id);
        entity.Property(x => x.KeyId).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Algorithm).HasMaxLength(20).IsRequired();
        entity.Property(x => x.PublicKey).HasMaxLength(200).IsRequired();

        entity.HasIndex(x => x.KeyId).IsUnique();
        entity.HasIndex(x => x.Enabled);
    }
}
