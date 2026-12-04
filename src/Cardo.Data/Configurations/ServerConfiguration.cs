using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class ServerNodeConfiguration : IEntityTypeConfiguration<ServerNode>
{
    public void Configure(EntityTypeBuilder<ServerNode> entity)
    {
        entity.ToTable("servers", "server", table =>
            table.HasCheckConstraint(
                "ck_servers_status",
                "status IN ('active', 'disabled')"));

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Hostname).HasMaxLength(255);
        entity.Property(x => x.DisplayAddress).HasMaxLength(255);
        entity.Property(x => x.Tags).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.ApprovalActions).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.MaintenanceMode).HasDefaultValue(false);

        entity.HasIndex(x => x.Name)
            .IsUnique()
            .HasFilter("deleted_at IS NULL");
        entity.HasIndex(x => x.EnvironmentId);
        entity.HasIndex(x => x.Status);

        entity.HasOne(x => x.Environment)
            .WithMany()
            .HasForeignKey(x => x.EnvironmentId)
            .OnDelete(DeleteBehavior.SetNull);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class ServerEnrollmentTokenConfiguration
    : IEntityTypeConfiguration<ServerEnrollmentToken>
{
    public void Configure(EntityTypeBuilder<ServerEnrollmentToken> entity)
    {
        entity.ToTable("agent_enrollment_tokens", "server");
        entity.HasKey(x => x.Id).HasName("pk_server_agent_enrollment_tokens");
        entity.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();

        entity.HasIndex(x => x.TokenHash)
            .IsUnique()
            .HasDatabaseName("ix_server_agent_enrollment_tokens_token_hash");
        entity.HasIndex(x => x.ExpiresAt)
            .HasDatabaseName("ix_server_agent_enrollment_tokens_expires_at");

        entity.HasOne(x => x.Server)
            .WithMany()
            .HasForeignKey(x => x.ServerId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ServerAgentCertificateConfiguration
    : IEntityTypeConfiguration<ServerAgentCertificate>
{
    public void Configure(EntityTypeBuilder<ServerAgentCertificate> entity)
    {
        entity.ToTable("agent_certificates", "server");
        entity.HasKey(x => x.Id).HasName("pk_server_agent_certificates");
        entity.Property(x => x.Serial).HasMaxLength(100).IsRequired();
        entity.Property(x => x.PreviousSerial).HasMaxLength(100);

        entity.HasIndex(x => x.Serial)
            .HasDatabaseName("ix_server_agent_certificates_serial");
        entity.HasIndex(x => x.ServerId)
            .HasDatabaseName("ix_server_agent_certificates_server_id");
        entity.HasIndex(x => x.PreviousSerial)
            .HasDatabaseName("ix_server_agent_certificates_previous_serial")
            .HasFilter("previous_serial IS NOT NULL");

        entity.HasOne(x => x.Server)
            .WithMany()
            .HasForeignKey(x => x.ServerId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
