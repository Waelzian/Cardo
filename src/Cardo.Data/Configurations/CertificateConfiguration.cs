using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class CertificateConfiguration : IEntityTypeConfiguration<Certificate>
{
    public void Configure(EntityTypeBuilder<Certificate> entity)
    {
        entity.ToTable("certificates", "control", table =>
        {
            table.HasCheckConstraint("ck_certificates_source", "source IN ('manual', 'acme')");
            table.HasCheckConstraint(
                "ck_certificates_status",
                "status IN ('pending', 'issuing', 'issued', 'failed', 'expiring', 'expired')");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Source).HasMaxLength(10).IsRequired();
        entity.Property(x => x.Pairs).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.AcmeDomains).HasColumnType("text[]");
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.LastError).HasMaxLength(1000);

        entity.HasIndex(x => new { x.EnvironmentId, x.Name }).IsUnique();
        entity.HasIndex(x => x.EnvironmentId);
        entity.HasIndex(x => x.AcmeIssuerId);
        entity.HasIndex(x => new { x.Source, x.AutoRenew, x.ExpiresAt });

        entity.HasOne<WorkspaceEnvironment>()
            .WithMany()
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.Restrict);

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
                "provider IN ('cloudflare', 'aliyun', 'dnspod', 'route53', 'webhook', 'http01')");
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
