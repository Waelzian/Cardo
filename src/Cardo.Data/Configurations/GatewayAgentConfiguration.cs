using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class GatewayAgentConfiguration : IEntityTypeConfiguration<GatewayAgent>
{
    public void Configure(EntityTypeBuilder<GatewayAgent> entity)
    {
        entity.ToTable("gateway_agents", "gateway", table =>
            table.HasCheckConstraint(
                "ck_gateway_agents_status",
                "status IN ('pending', 'active', 'draining', 'revoked')"));

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.AgentVersion).HasMaxLength(50);
        entity.Property(x => x.Os).HasMaxLength(50);
        entity.Property(x => x.Arch).HasMaxLength(50);
        entity.Property(x => x.Capabilities).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.CertificateSerial).HasMaxLength(100);
        entity.Property(x => x.PreviousCertificateSerial).HasMaxLength(100);
        entity.Property(x => x.LastError).HasMaxLength(1000);
        entity.Property(x => x.LastErrorCode).HasMaxLength(64);

        entity.HasIndex(x => new { x.DeploymentId, x.Name })
            .IsUnique()
            .HasFilter("status <> 'revoked'");
        entity.HasIndex(x => new { x.DeploymentId, x.Status });
        entity.HasIndex(x => x.LastSeenAt);
        entity.HasIndex(x => x.InstanceId)
            .IsUnique()
            .HasFilter("instance_id IS NOT NULL");

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.Instance)
            .WithOne(x => x.Agent)
            .HasForeignKey<GatewayAgent>(x => x.InstanceId)
            .OnDelete(DeleteBehavior.SetNull);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class GatewayAgentEnrollmentTokenConfiguration
    : IEntityTypeConfiguration<GatewayAgentEnrollmentToken>
{
    public void Configure(EntityTypeBuilder<GatewayAgentEnrollmentToken> entity)
    {
        entity.ToTable("agent_enrollment_tokens", "gateway");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.TokenHash).HasMaxLength(64).IsRequired();

        entity.HasIndex(x => x.TokenHash).IsUnique();
        entity.HasIndex(x => x.ExpiresAt);

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne<GatewayInstance>()
            .WithMany()
            .HasForeignKey(x => x.InstanceId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class GatewayAgentCaConfiguration : IEntityTypeConfiguration<GatewayAgentCa>
{
    public void Configure(EntityTypeBuilder<GatewayAgentCa> entity)
    {
        entity.ToTable("agent_ca", "control", table =>
            table.HasCheckConstraint("ck_agent_ca_singleton", "id = 1"));

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.Property(x => x.CertificatePem).IsRequired();
        entity.Property(x => x.PrivateKeyCiphertext).IsRequired();
    }
}

public sealed class GatewayAgentCommandConfiguration : IEntityTypeConfiguration<GatewayAgentCommand>
{
    public void Configure(EntityTypeBuilder<GatewayAgentCommand> entity)
    {
        entity.ToTable("agent_commands", "gateway", table =>
            table.HasCheckConstraint(
                "ck_agent_commands_status",
                "status IN ('queued', 'claimed', 'succeeded', 'failed', 'timed_out', 'canceled')"));

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Kind).HasMaxLength(40).IsRequired();
        entity.Property(x => x.Payload).HasColumnType("jsonb").IsRequired();
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.Result).HasColumnType("jsonb");
        entity.Property(x => x.Error).HasMaxLength(2000);

        entity.HasIndex(x => new { x.AgentId, x.Status });
        entity.HasIndex(x => new { x.Status, x.LeaseUntil });
        entity.HasIndex(x => new { x.DeploymentId, x.Kind, x.CreatedAt });
        entity.HasIndex(x => x.InstanceId);

        entity.HasOne(x => x.Agent)
            .WithMany()
            .HasForeignKey(x => x.AgentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.Instance)
            .WithMany()
            .HasForeignKey(x => x.InstanceId)
            .OnDelete(DeleteBehavior.SetNull);

        entity.HasOne(x => x.Deployment)
            .WithMany()
            .HasForeignKey(x => x.DeploymentId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(x => x.Installation)
            .WithMany()
            .HasForeignKey(x => x.InstallationId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
