using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class OidcConsentConfiguration : IEntityTypeConfiguration<OidcConsent>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<OidcConsent> entity)
    {
        entity.ToTable("consents", "oidc");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.ScopeName).HasMaxLength(128).IsRequired();
        entity.Property(x => x.Source).HasMaxLength(16).IsRequired();
        entity.HasIndex(x => new { x.UserId, x.ClientId, x.ScopeName })
            .IsUnique()
            .HasFilter("revoked_at IS NULL");
        entity.HasIndex(x => x.ClientId);
        entity.HasIndex(x => x.ResourceId);

        entity.HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.Client)
            .WithMany()
            .HasForeignKey(x => x.ClientId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.Resource)
            .WithMany()
            .HasForeignKey(x => x.ResourceId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class OidcSigningKeyConfiguration : IEntityTypeConfiguration<OidcSigningKey>, IIdpConfiguration
{
    public void Configure(EntityTypeBuilder<OidcSigningKey> entity)
    {
        entity.ToTable("signing_keys", "oidc", table =>
            table.HasCheckConstraint("ck_oidc_signing_key_status", "status IN ('active','retiring','retired')"));

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Kid).HasMaxLength(128).IsRequired();
        entity.Property(x => x.Alg).HasMaxLength(16).IsRequired();
        entity.Property(x => x.PublicJwk).IsRequired();
        entity.Property(x => x.PrivateKeyProtected).IsRequired();
        entity.Property(x => x.Status).HasMaxLength(16).IsRequired();
        entity.HasIndex(x => x.Kid).IsUnique();
        entity.HasIndex(x => x.Status);
        entity.Property<uint>("xmin").IsRowVersion();
    }
}
