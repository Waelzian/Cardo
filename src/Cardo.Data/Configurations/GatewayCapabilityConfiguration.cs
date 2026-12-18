using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayConsumerConfiguration : IEntityTypeConfiguration<GatewayConsumer>
{
    public void Configure(EntityTypeBuilder<GatewayConsumer> entity)
    {
        entity.ToTable("consumers", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Username).HasMaxLength(64).IsRequired();
        entity.Property(x => x.DisplayName).HasMaxLength(100).IsRequired();

        entity.HasIndex(x => new { x.EnvironmentId, x.DeploymentId, x.Username }).IsUnique();
        entity.HasIndex(x => x.EnvironmentId);
        entity.HasIndex(x => x.ConsumerGroupId);

        entity.HasOne<WorkspaceEnvironment>()
            .WithMany()
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.Restrict);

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

        entity.HasIndex(x => new { x.EnvironmentId, x.DeploymentId, x.Name }).IsUnique();
        entity.HasIndex(x => x.EnvironmentId);

        entity.HasOne<WorkspaceEnvironment>()
            .WithMany()
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.Restrict);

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
