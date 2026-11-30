using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayCertificateConfiguration : IEntityTypeConfiguration<GatewayCertificate>
{
    public void Configure(EntityTypeBuilder<GatewayCertificate> entity)
    {
        entity.ToTable("certificates", "gateway", table =>
        {
            table.HasCheckConstraint(
                "ck_certificates_usage",
                "usage IN ('server', 'client')");
            table.HasCheckConstraint(
                "ck_certificates_source",
                "source IN ('manual', 'acme')");
            table.HasCheckConstraint(
                "ck_certificates_status",
                "status IN ('pending', 'issuing', 'sync_pending', 'issued', 'failed', 'expiring', 'expired', 'sync_failed')");
            table.HasCheckConstraint(
                "ck_certificates_server_sni",
                "source <> 'manual' OR usage <> 'server' OR cardinality(snis) > 0");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Usage).HasMaxLength(10).IsRequired();
        entity.Property(x => x.Source).HasMaxLength(10).IsRequired();
        entity.Property(x => x.Pairs).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.Snis).HasColumnType("text[]");
        entity.Property(x => x.SslProtocols).HasColumnType("text[]");
        entity.Property(x => x.AcmeDomains).HasColumnType("text[]");
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.LastError).HasMaxLength(1000);

        entity.HasIndex(x => new { x.DeploymentId, x.Name }).IsUnique();
        entity.HasIndex(x => x.DeploymentId);
        entity.HasIndex(x => x.AcmeIssuerId);
        entity.HasIndex(x => new { x.Source, x.AutoRenew, x.ExpiresAt });

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.AcmeIssuer)
            .WithMany()
            .HasForeignKey(x => x.AcmeIssuerId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class CertificateIssuerConfiguration : IEntityTypeConfiguration<CertificateIssuer>
{
    public void Configure(EntityTypeBuilder<CertificateIssuer> entity)
    {
        entity.ToTable("certificate_issuers", "control", table =>
        {
            table.HasCheckConstraint(
                "ck_certificate_issuers_provider",
                "provider IN ('cloudflare', 'aliyun')");
            table.HasCheckConstraint(
                "ck_certificate_issuers_directory",
                "acme_directory IN ('letsencrypt-staging', 'letsencrypt-production')"
                + " OR acme_directory ~ '^https?://'");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Provider).HasMaxLength(20).IsRequired();
        entity.Property(x => x.AcmeDirectory).HasMaxLength(255).IsRequired();
        entity.Property(x => x.AccountEmail).HasMaxLength(255).IsRequired();
        entity.Property(x => x.ProviderCredentialsCiphertext).IsRequired();
        entity.HasIndex(x => x.Name).IsUnique();
        entity.Property<uint>("xmin").IsRowVersion();
    }
}


public sealed class GatewayConsumerConfiguration : IEntityTypeConfiguration<GatewayConsumer>
{
    public void Configure(EntityTypeBuilder<GatewayConsumer> entity)
    {
        entity.ToTable("consumers", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Username).HasMaxLength(64).IsRequired();
        entity.Property(x => x.DisplayName).HasMaxLength(100).IsRequired();

        entity.HasIndex(x => new { x.DeploymentId, x.Username }).IsUnique();
        entity.HasIndex(x => x.ConsumerGroupId);

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.ConsumerGroup)
            .WithMany(x => x.Consumers)
            .HasForeignKey(x => x.ConsumerGroupId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class GatewayConsumerGroupConfiguration : IEntityTypeConfiguration<GatewayConsumerGroup>
{
    public void Configure(EntityTypeBuilder<GatewayConsumerGroup> entity)
    {
        entity.ToTable("consumer_groups", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(500);
        entity.Property(x => x.Plugins).HasColumnType("jsonb").IsRequired();

        entity.HasIndex(x => new { x.DeploymentId, x.Name }).IsUnique();

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class GatewayConsumerCredentialConfiguration
    : IEntityTypeConfiguration<GatewayConsumerCredential>
{
    public void Configure(EntityTypeBuilder<GatewayConsumerCredential> entity)
    {
        entity.ToTable("consumer_credentials", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Type).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Name).HasMaxLength(100);
        entity.Property(x => x.Identifier).HasMaxLength(256);
        entity.Property(x => x.SecretPrefix).HasMaxLength(16).IsRequired();
        entity.Property(x => x.IdentityHash).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Config).HasColumnType("jsonb").IsRequired();

        entity.HasIndex(x => x.IdentityHash).IsUnique();
        entity.HasIndex(x => new { x.ConsumerId, x.RevokedAt });
        entity.HasIndex(x => new { x.ConsumerId, x.Type });

        entity.HasOne(x => x.Consumer)
            .WithMany(x => x.Credentials)
            .HasForeignKey(x => x.ConsumerId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasMany(x => x.Secrets)
            .WithOne(x => x.Credential)
            .HasForeignKey(x => x.CredentialId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class GatewayConsumerCredentialSecretConfiguration
    : IEntityTypeConfiguration<GatewayConsumerCredentialSecret>
{
    public void Configure(EntityTypeBuilder<GatewayConsumerCredentialSecret> entity)
    {
        entity.ToTable("consumer_credential_secrets", "gateway");
        entity.HasKey(x => new { x.CredentialId, x.FieldPath });
        entity.Property(x => x.FieldPath).HasMaxLength(300);
        entity.Property(x => x.Ciphertext).IsRequired();

        entity.HasOne(x => x.Credential)
            .WithMany(x => x.Secrets)
            .HasForeignKey(x => x.CredentialId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class GatewayGlobalPluginConfiguration : IEntityTypeConfiguration<GatewayGlobalPlugin>
{
    public void Configure(EntityTypeBuilder<GatewayGlobalPlugin> entity)
    {
        entity.ToTable("global_plugins", "gateway");
        entity.HasKey(x => x.DeploymentId);
        entity.Property(x => x.Plugins).HasColumnType("jsonb").IsRequired();

        entity.HasOne(x => x.Deployment)
            .WithOne()
            .HasForeignKey<GatewayGlobalPlugin>(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class GatewayPluginSecretConfiguration : IEntityTypeConfiguration<GatewayPluginSecret>
{
    public void Configure(EntityTypeBuilder<GatewayPluginSecret> entity)
    {
        entity.ToTable("plugin_secrets", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.OwnerKind).HasMaxLength(20).IsRequired();
        entity.Property(x => x.OwnerId).HasMaxLength(64).IsRequired();
        entity.Property(x => x.FieldPath).HasMaxLength(300).IsRequired();
        entity.Property(x => x.Ciphertext).IsRequired();

        entity.HasIndex(x => new { x.OwnerKind, x.OwnerId, x.FieldPath }).IsUnique();
        entity.HasIndex(x => x.DeploymentId);
    }
}

public sealed class SnapshotSecretConfiguration : IEntityTypeConfiguration<SnapshotSecret>
{
    public void Configure(EntityTypeBuilder<SnapshotSecret> entity)
    {
        entity.ToTable("snapshot_secrets", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Kind).HasMaxLength(20).IsRequired();
        entity.Property(x => x.ResourceId).HasMaxLength(64).IsRequired();
        entity.Property(x => x.FieldPath).HasMaxLength(300).IsRequired();
        entity.Property(x => x.Ciphertext).IsRequired();

        entity.HasIndex(x => new { x.SnapshotId, x.Kind, x.ResourceId, x.FieldPath }).IsUnique();

        entity.HasOne(x => x.Snapshot)
            .WithMany()
            .HasForeignKey(x => x.SnapshotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class GatewayPluginCatalogEntryConfiguration
    : IEntityTypeConfiguration<GatewayPluginCatalogEntry>
{
    public void Configure(EntityTypeBuilder<GatewayPluginCatalogEntry> entity)
    {
        entity.ToTable("plugin_catalog", "gateway");
        entity.HasKey(x => new { x.DeploymentId, x.Name });
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Schema).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.MetadataSchema).HasColumnType("jsonb");
        entity.Property(x => x.ConsumerSchema).HasColumnType("jsonb");
        entity.Property(x => x.HasMetadataSchema).HasDefaultValue(false);
        entity.HasIndex(x => x.DeploymentId);
    }
}
