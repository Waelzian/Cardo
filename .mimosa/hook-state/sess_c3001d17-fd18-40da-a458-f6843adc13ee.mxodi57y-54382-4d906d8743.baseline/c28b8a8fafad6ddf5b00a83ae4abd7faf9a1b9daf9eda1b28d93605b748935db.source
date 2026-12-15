using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class ServerTaskConfiguration : IEntityTypeConfiguration<ServerTask>
{
    public void Configure(EntityTypeBuilder<ServerTask> entity)
    {
        entity.ToTable("server_tasks", "server");
        entity.HasKey(x => x.Id).HasName("pk_server_tasks");
        entity.Property(x => x.Action).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Target).HasMaxLength(255).IsRequired();
        entity.Property(x => x.TargetMode).HasMaxLength(20).IsRequired();
        entity.Property(x => x.TargetDetail).IsRequired();
        entity.Property(x => x.Reason).HasMaxLength(500);
        entity.Property(x => x.RequestedByName).HasMaxLength(128);
        entity.Property(x => x.IdempotencyKey).HasMaxLength(64);

        entity.HasIndex(x => new { x.CreatedAt, x.Id })
            .HasDatabaseName("ix_server_tasks_created_at_id")
            .IsDescending(true, true);
        entity.HasIndex(x => x.IdempotencyKey)
            .HasDatabaseName("ix_server_tasks_idempotency_key")
            .IsUnique()
            .HasFilter("idempotency_key IS NOT NULL");

        entity.HasMany(x => x.Commands)
            .WithOne()
            .HasForeignKey(x => x.TaskId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
