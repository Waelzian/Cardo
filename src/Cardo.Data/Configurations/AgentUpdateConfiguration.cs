using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class AgentReleaseConfiguration : IEntityTypeConfiguration<AgentRelease>
{
    public void Configure(EntityTypeBuilder<AgentRelease> entity)
    {
        entity.ToTable("agent_releases", "server");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Version).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Platform).HasMaxLength(16).IsRequired();
        entity.Property(x => x.Arch).HasMaxLength(16).IsRequired();
        entity.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Signature).HasMaxLength(256).IsRequired();
        entity.Property(x => x.FileName).HasMaxLength(255).IsRequired();
        entity.Property(x => x.CreatedByName).HasMaxLength(128);
        entity.HasIndex(x => new { x.Platform, x.Arch, x.Version }).IsUnique();
        entity.HasIndex(x => x.CreatedAt).IsDescending();
    }
}

public sealed class AgentUpdateJobConfiguration : IEntityTypeConfiguration<AgentUpdateJob>
{
    public void Configure(EntityTypeBuilder<AgentUpdateJob> entity)
    {
        entity.ToTable("agent_update_jobs", "server", table =>
            table.HasCheckConstraint(
                "ck_agent_update_jobs_status",
                "status IN ('running', 'paused', 'completed', 'failed')"));

        entity.HasKey(x => x.Id);
        entity.Property(x => x.ScopeMode).HasMaxLength(16).IsRequired();
        entity.Property(x => x.ScopeValue).HasMaxLength(255);
        entity.Property(x => x.Status).HasMaxLength(16).IsRequired();
        entity.Property(x => x.CreatedByName).HasMaxLength(128);
        entity.HasIndex(x => new { x.CreatedAt, x.Id }).IsDescending(true, true);
        entity.HasOne(x => x.Release)
            .WithMany()
            .HasForeignKey(x => x.ReleaseId)
            .OnDelete(DeleteBehavior.Restrict);
        entity.HasMany(x => x.Targets)
            .WithOne(x => x.Job)
            .HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AgentUpdateTargetConfiguration : IEntityTypeConfiguration<AgentUpdateTarget>
{
    public void Configure(EntityTypeBuilder<AgentUpdateTarget> entity)
    {
        entity.ToTable("agent_update_targets", "server", table =>
            table.HasCheckConstraint(
                "ck_agent_update_targets_status",
                "status IN ('pending', 'running', 'succeeded', 'failed', 'skipped')"));

        entity.HasKey(x => x.Id);
        entity.Property(x => x.Status).HasMaxLength(16).IsRequired();
        entity.Property(x => x.Error).HasMaxLength(512);
        entity.HasIndex(x => new { x.JobId, x.ServerId }).IsUnique();
        entity.HasIndex(x => new { x.Status, x.Stage });
        entity.HasOne(x => x.Server)
            .WithMany()
            .HasForeignKey(x => x.ServerId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
