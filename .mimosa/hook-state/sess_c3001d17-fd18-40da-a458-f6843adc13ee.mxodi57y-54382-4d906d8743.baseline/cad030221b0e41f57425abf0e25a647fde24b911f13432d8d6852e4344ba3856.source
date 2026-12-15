using Cardo.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Cardo.Data.Configurations;

public sealed class ServerCommandConfiguration : IEntityTypeConfiguration<ServerCommand>
{
    public void Configure(EntityTypeBuilder<ServerCommand> entity)
    {
        entity.ToTable("server_commands", "server", table =>
            table.HasCheckConstraint(
                "ck_server_commands_status",
                "status IN ('pending_approval', 'queued', 'running', 'succeeded', 'failed', 'rejected')"));

        entity.HasKey(x => x.Id).HasName("pk_server_commands");
        entity.Property(x => x.Action).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Target).HasMaxLength(255).IsRequired();
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.RequestedByName).HasMaxLength(128);
        entity.Property(x => x.ApprovedByName).HasMaxLength(128);
        entity.Property(x => x.IdempotencyKey).HasMaxLength(64);
        entity.Property(x => x.ParametersJson).HasMaxLength(2000);

        entity.HasIndex(x => new { x.ServerId, x.RequestedAt })
            .HasDatabaseName("ix_server_commands_server_id_requested_at")
            .IsDescending(false, true);
        entity.HasIndex(x => x.Status).HasDatabaseName("ix_server_commands_status");
        entity.HasIndex(x => x.TaskId).HasDatabaseName("ix_server_commands_task_id");
        entity.HasIndex(x => new { x.ServerId, x.IdempotencyKey })
            .HasDatabaseName("ix_server_commands_server_id_idempotency_key")
            .IsUnique()
            .HasFilter("idempotency_key IS NOT NULL");

        entity.HasOne(x => x.Server)
            .WithMany()
            .HasForeignKey(x => x.ServerId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class ServerTerminalSessionConfiguration
    : IEntityTypeConfiguration<ServerTerminalSession>
{
    public void Configure(EntityTypeBuilder<ServerTerminalSession> entity)
    {
        entity.ToTable("terminal_sessions", "server", table =>
            table.HasCheckConstraint(
                "ck_server_terminal_sessions_status",
                "status IN ('open', 'closed')"));

        entity.HasKey(x => x.Id).HasName("pk_server_terminal_sessions");
        entity.Property(x => x.Shell).HasMaxLength(100).IsRequired();
        entity.Property(x => x.ContainerId).HasMaxLength(128);
        entity.Property(x => x.ContainerUser).HasMaxLength(128);
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.OpenedByName).HasMaxLength(128);
        entity.Property(x => x.RecordingSha256).HasMaxLength(64);
        entity.Property(x => x.CloseReason).HasMaxLength(32);

        entity.HasIndex(x => new { x.ServerId, x.OpenedAt })
            .HasDatabaseName("ix_server_terminal_sessions_server_id_opened_at")
            .IsDescending(false, true);
        entity.HasIndex(x => x.Status).HasDatabaseName("ix_server_terminal_sessions_status");

        entity.HasOne(x => x.Server)
            .WithMany()
            .HasForeignKey(x => x.ServerId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}

public sealed class ServerFileTransferConfiguration
    : IEntityTypeConfiguration<ServerFileTransfer>
{
    public void Configure(EntityTypeBuilder<ServerFileTransfer> entity)
    {
        entity.ToTable("file_transfers", "server", table =>
        {
            table.HasCheckConstraint(
                "ck_server_file_transfers_direction",
                "direction IN ('upload', 'download', 'operation')");
            table.HasCheckConstraint(
                "ck_server_file_transfers_status",
                "status IN ('pending', 'succeeded', 'failed')");
        });

        entity.HasKey(x => x.Id).HasName("pk_server_file_transfers");
        entity.Property(x => x.Direction).HasMaxLength(10).IsRequired();
        entity.Property(x => x.Path).HasMaxLength(1024).IsRequired();
        entity.Property(x => x.Sha256).HasMaxLength(64);
        entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
        entity.Property(x => x.RequestedByName).HasMaxLength(128);

        entity.HasIndex(x => new { x.ServerId, x.StartedAt })
            .HasDatabaseName("ix_server_file_transfers_server_id_started_at")
            .IsDescending(false, true);

        entity.HasOne(x => x.Server)
            .WithMany()
            .HasForeignKey(x => x.ServerId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Property<uint>("xmin").IsRowVersion();
    }
}
