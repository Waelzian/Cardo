using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class CertificateOrderConfiguration : IEntityTypeConfiguration<CertificateOrder>
{
    public void Configure(EntityTypeBuilder<CertificateOrder> entity)
    {
        entity.ToTable("certificate_orders", "control", table =>
        {
            table.HasCheckConstraint(
                "ck_certificate_orders_status",
                "status IN ('pending', 'ready', 'processing', 'valid', 'completed', 'failed')");
            table.HasCheckConstraint(
                "ck_certificate_orders_stage",
                "stage IN ('order_created', 'dns_created', 'dns_ready', 'challenge_valid',"
                + " 'ready_to_finalize', 'finalized', 'downloading', 'completed', 'failed')");
        });

        entity.HasKey(x => x.Id);
        entity.Property(x => x.OrderUrl).HasMaxLength(2048).IsRequired();
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.Stage).HasMaxLength(30).IsRequired();
        entity.Property(x => x.Domains).HasColumnType("text[]");
        entity.Property(x => x.DnsRecords).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.LastError).HasMaxLength(1000);

        entity.HasIndex(x => x.EnvironmentId);
        entity.HasIndex(x => new { x.CertificateId, x.CreatedAt });
        entity.HasIndex(x => x.CertificateId)
            .IsUnique()
            .HasFilter("status NOT IN ('completed', 'failed')");

        entity.HasOne<WorkspaceEnvironment>()
            .WithMany()
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.Restrict);

        entity.HasOne(x => x.Certificate)
            .WithMany()
            .HasForeignKey(x => x.CertificateId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
