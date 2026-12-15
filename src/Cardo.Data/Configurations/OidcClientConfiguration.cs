using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class OidcClientConfiguration : IEntityTypeConfiguration<OidcClient>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<OidcClient> entity)
    {
        entity.ToTable("clients", "oidc", table =>
        {
            table.HasCheckConstraint("ck_oidc_clients_type", "type IN ('web','spa','native','device','service')");
            table.HasCheckConstraint("ck_oidc_clients_consent_mode", "consent_mode IN ('user','preauthorized')");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.ClientId).HasMaxLength(64).IsRequired();
        entity.Property(x => x.DisplayName).HasMaxLength(128).IsRequired();
        entity.Property(x => x.Description).HasMaxLength(512);
        entity.Property(x => x.Type).HasMaxLength(16).IsRequired();
        entity.Property(x => x.ConsentMode).HasMaxLength(16).IsRequired();
        entity.Property(x => x.IsSystem).HasDefaultValue(false);
        entity.HasIndex(x => x.ClientId).IsUnique();
        entity.HasIndex(x => x.Enabled);

        entity.HasMany(x => x.RedirectUris)
            .WithOne(x => x.Client)
            .HasForeignKey(x => x.ClientId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasMany(x => x.Secrets)
            .WithOne(x => x.Client)
            .HasForeignKey(x => x.ClientId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasMany(x => x.AllowedResources)
            .WithOne(x => x.Client)
            .HasForeignKey(x => x.ClientId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasMany(x => x.AllowedScopes)
            .WithOne(x => x.Client)
            .HasForeignKey(x => x.ClientId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class OidcClientRedirectUriConfiguration : IEntityTypeConfiguration<OidcClientRedirectUri>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<OidcClientRedirectUri> entity)
    {
        entity.ToTable("client_redirect_uris", "oidc", table =>
            table.HasCheckConstraint("ck_oidc_redirect_kind", "kind IN ('redirect','post_logout')"));

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Uri).HasMaxLength(2048).IsRequired();
        entity.Property(x => x.Kind).HasMaxLength(16).IsRequired();
        entity.HasIndex(x => new { x.ClientId, x.Kind, x.Uri }).IsUnique();
    }
}

public sealed class OidcClientSecretConfiguration : IEntityTypeConfiguration<OidcClientSecret>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<OidcClientSecret> entity)
    {
        entity.ToTable("client_secrets", "oidc");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.SecretHash).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Hint).HasMaxLength(32).IsRequired();
        entity.HasIndex(x => x.SecretHash).IsUnique();
        entity.HasIndex(x => new { x.ClientId, x.RevokedAt });
        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class OidcClientAllowedResourceConfiguration : IEntityTypeConfiguration<OidcClientAllowedResource>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<OidcClientAllowedResource> entity)
    {
        entity.ToTable("client_allowed_resources", "oidc");
        entity.HasKey(x => new { x.ClientId, x.ResourceId });

        entity.HasOne(x => x.Client)
            .WithMany(x => x.AllowedResources)
            .HasForeignKey(x => x.ClientId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.Resource)
            .WithMany()
            .HasForeignKey(x => x.ResourceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class OidcClientAllowedScopeConfiguration : IEntityTypeConfiguration<OidcClientAllowedScope>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<OidcClientAllowedScope> entity)
    {
        entity.ToTable("client_allowed_scopes", "oidc");
        entity.HasKey(x => new { x.ClientId, x.ScopeId });

        entity.HasOne(x => x.Client)
            .WithMany(x => x.AllowedScopes)
            .HasForeignKey(x => x.ClientId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.Scope)
            .WithMany()
            .HasForeignKey(x => x.ScopeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
