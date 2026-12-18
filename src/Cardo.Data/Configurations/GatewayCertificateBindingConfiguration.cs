using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayCertificateBindingConfiguration : IEntityTypeConfiguration<GatewayCertificateBinding>
{
    public void Configure(EntityTypeBuilder<GatewayCertificateBinding> entity)
    {
        entity.ToTable("certificate_bindings", "gateway", table =>
        {
            table.HasCheckConstraint(
                "ck_certificate_bindings_usage",
                "usage IN ('server', 'client')");
            table.HasCheckConstraint(
                "ck_certificate_bindings_status",
                "status IN ('pending', 'syncing', 'applied', 'failed', 'blocked')");
            table.HasCheckConstraint(
                "ck_certificate_bindings_server_sni",
                "usage <> 'server' OR cardinality(snis) > 0");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Usage).HasMaxLength(10).IsRequired();
        entity.Property(x => x.Snis).HasColumnType("text[]");
        entity.Property(x => x.SslProtocols).HasColumnType("text[]");
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.LastError).HasMaxLength(1000);

        entity.HasIndex(x => new { x.EnvironmentId, x.DeploymentId, x.Name }).IsUnique();
        entity.HasIndex(x => new { x.DeploymentId, x.CertificateId, x.Usage }).IsUnique();
        entity.HasIndex(x => x.EnvironmentId);
        entity.HasIndex(x => x.DeploymentId);
        entity.HasIndex(x => x.CertificateId);
        entity.HasIndex(x => x.Status);

        entity.HasOne<WorkspaceEnvironment>()
            .WithMany()
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.Certificate)
            .WithMany()
            .HasForeignKey(x => x.CertificateId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}
