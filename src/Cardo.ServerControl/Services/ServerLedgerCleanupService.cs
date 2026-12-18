using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 命令、文件传输与终端会话台账的单条清理。只允许删除终态记录，
/// 审计事件不可删除；删除行与审计写入在同一事务内完成。
/// </summary>
public sealed class ServerLedgerCleanupService(
    CardoDbContext db,
    TerminalRecordingService recordings,
    AuditEventWriter audit)
{
    public async Task DeleteCommandAsync(
        Guid serverId,
        Guid commandId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await EnsureServerAsync(serverId, cancellationToken);

        var command = await db.ServerCommands
                          .FirstOrDefaultAsync(
                              x => x.Id == commandId && x.ServerId == serverId,
                              cancellationToken)
                      ?? throw BusinessErrorException.NotFound("命令");

        if (command.Status is not (
                ServerCommandStatuses.Succeeded
                or ServerCommandStatuses.Failed
                or ServerCommandStatuses.Rejected))
        {
            throw BusinessErrorException.Conflict(
                "command_not_terminal",
                "只能删除已结束的命令记录。");
        }

        if (command.TaskId is not null)
        {
            throw BusinessErrorException.Conflict(
                "command_locked_by_task",
                "批量任务子命令不属于节点历史，不能单独删除。");
        }

        var detail = JsonSerializer.Serialize(new
        {
            command.Id,
            command.Action,
            command.Target,
            command.Status,
            command.RequestedAt,
            command.CompletedAt,
            command.ExitCode,
        });

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.ServerCommands.Remove(command);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "server.command.deleted",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            detail,
            actor.IpAddress,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task DeleteTransferAsync(
        Guid serverId,
        Guid transferId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await EnsureServerAsync(serverId, cancellationToken);

        var transfer = await db.ServerFileTransfers
                           .FirstOrDefaultAsync(
                               x => x.Id == transferId && x.ServerId == serverId,
                               cancellationToken)
                       ?? throw BusinessErrorException.NotFound("传输记录");

        if (transfer.Status is not (
                ServerFileTransferStatuses.Succeeded
                or ServerFileTransferStatuses.Failed))
        {
            throw BusinessErrorException.Conflict(
                "transfer_not_terminal",
                "只能删除已结束的传输记录。");
        }

        var detail = JsonSerializer.Serialize(new
        {
            transfer.Id,
            transfer.Direction,
            transfer.Path,
            transfer.Status,
            transfer.SizeBytes,
            transfer.Sha256,
            transfer.StartedAt,
            transfer.CompletedAt,
        });

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.ServerFileTransfers.Remove(transfer);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "server.file.transfer_deleted",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            detail,
            actor.IpAddress,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task DeleteTerminalSessionAsync(
        Guid serverId,
        Guid sessionId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await EnsureServerAsync(serverId, cancellationToken);

        var session = await db.ServerTerminalSessions
                          .FirstOrDefaultAsync(
                              x => x.Id == sessionId && x.ServerId == serverId,
                              cancellationToken)
                      ?? throw BusinessErrorException.NotFound("终端会话");

        if (session.Status != ServerTerminalStatuses.Closed)
        {
            throw BusinessErrorException.Conflict(
                "terminal_session_open",
                "终端会话仍在进行中，请先断开终端。");
        }

        var detail = JsonSerializer.Serialize(new
        {
            session.Id,
            session.Shell,
            session.OpenedAt,
            session.EndedAt,
            session.BytesRecorded,
            session.RecordingSha256,
            session.CloseReason,
        });

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.ServerTerminalSessions.Remove(session);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "server.terminal.session_deleted",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            detail,
            actor.IpAddress,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        // 先删台账并提交审计，再清理录制文件；文件占用只留下可重试的孤儿文件，
        // 不会因为文件删除失败而丢失台账或产生未审计删除。
        try
        {
            _ = recordings.TryDelete(serverId, sessionId);
        }
        catch (Exception)
        {
            // 文件清理失败不影响已提交的台账删除。
        }
    }

    private async Task EnsureServerAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var exists = await db.Servers.AnyAsync(
            x => x.Id == serverId && x.DeletedAt == null,
            cancellationToken);

        if (!exists)
        {
            throw BusinessErrorException.NotFound("服务器");
        }
    }
}
