using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>Web 终端会话：只读/在线/能力校验、ticket 签发、列表与录制读取。</summary>
public sealed partial class TerminalSessionService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    TerminalTicketStore tickets,
    TerminalRecordingService recordings,
    AuditEventWriter audit,
    IOptions<ServerRecordingOptions> options,
    IClock clock)
{
    public async Task<TerminalTicketResponse> CreateAsync(
        Guid serverId,
        CreateTerminalSessionRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await db.Servers.FirstOrDefaultAsync(
                         x => x.Id == serverId && x.DeletedAt == null,
                         cancellationToken)
                     ?? throw BusinessErrorException.NotFound("服务器");

        if (server.Status != ServerStatuses.Active)
        {
            await WriteOpenDeniedAsync(serverId, actor, "server_disabled", "服务器已停用，禁止打开终端。", cancellationToken);
            throw new BusinessErrorException(409, "server_disabled", "服务器已停用，禁止打开终端。");
        }

        if (!server.TerminalEnabled)
        {
            await WriteOpenDeniedAsync(serverId, actor, "terminal_disabled", "服务器未开启终端能力。", cancellationToken);
            throw new BusinessErrorException(403, "terminal_disabled", "服务器未开启终端能力。");
        }

        if (server.ReadOnly)
        {
            await WriteOpenDeniedAsync(serverId, actor, "server_read_only", "服务器处于只读模式，禁止打开终端。", cancellationToken);
            throw new BusinessErrorException(409, "server_read_only", "服务器处于只读模式，禁止打开终端。");
        }

        if (!hub.IsOnline(serverId))
        {
            await WriteOpenDeniedAsync(serverId, actor, "agent_offline", "服务器代理不在线。", cancellationToken);
            throw new BusinessErrorException(409, "agent_offline", "服务器代理不在线。");
        }

        var limit = Math.Max(1, options.Value.MaxTerminalSessionsPerServer);
        var now = clock.UtcNow;

        // 创建会话后从未连上 WebSocket 的记录会一直占用配额（reconciliation 只按 2×idle 收敛）。
        // 在与终端空闲超时相同的窗口后，关闭“零字节”的 open 会话；真正连上的会话由桥接层空闲超时处理。
        var idleCutoff = now.AddSeconds(
            -Math.Clamp(options.Value.TerminalIdleTimeoutSeconds, 30, 86400));
        var abandoned = await db.ServerTerminalSessions
            .Where(x => x.ServerId == serverId
                        && x.Status == ServerTerminalStatuses.Open
                        && x.BytesRecorded == 0
                        && x.OpenedAt < idleCutoff)
            .ToListAsync(cancellationToken);

        if (abandoned.Count > 0)
        {
            foreach (var stale in abandoned)
            {
                stale.Status = ServerTerminalStatuses.Closed;
                stale.EndedAt = now;
                stale.CloseReason = "never_connected";
                stale.LastError ??= "终端会话未建立 WebSocket 连接，已自动关闭。";
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        var open = await db.ServerTerminalSessions.CountAsync(
            x => x.ServerId == serverId && x.Status == ServerTerminalStatuses.Open,
            cancellationToken);

        if (open >= limit)
        {
            var message = $"服务器并发终端会话已达到上限（{limit}）。";
            await WriteOpenDeniedAsync(serverId, actor, "quota_exceeded", message, cancellationToken);
            throw new BusinessErrorException(429, "quota_exceeded", message);
        }

        var containerId = NormalizeContainerId(request.ContainerId);
        var containerUser = NormalizeContainerUser(request.User);

        var session = new ServerTerminalSession
        {
            Id = Guid.CreateVersion7(),
            ServerId = serverId,
            Shell = ResolveShell(request.Shell),
            ContainerId = containerId,
            ContainerUser = containerUser,
            Status = ServerTerminalStatuses.Open,
            Cols = Math.Clamp(request.Cols ?? 120, 20, 500),
            Rows = Math.Clamp(request.Rows ?? 32, 5, 200),
            OpenedByUserId = actor.Id,
            OpenedByName = ServerCommandSupport.Trim(actor.Name, 128),
            OpenedAt = now,
        };

        db.ServerTerminalSessions.Add(session);

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "server.terminal.open",
                actor.Id,
                actor.Name,
                "server",
                serverId.ToString(),
                JsonSerializer.Serialize(new
                {
                    session.Id,
                    session.Shell,
                    session.Cols,
                    session.Rows,
                    session.ContainerId,
                    session.ContainerUser,
                }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        var (ticket, value) = tickets.Issue(serverId, session.Id, actor.Id, actor.Name);

        var url = $"/api/servers/{serverId}/terminal-sessions/{session.Id}/ws";
        return new TerminalTicketResponse(session.Id, url, ticket, value.ExpiresAt);
    }

    public async Task<TerminalSessionListResponse> ListAsync(
        Guid serverId,
        int? limit,
        string? cursor,
        CancellationToken cancellationToken)
    {
        await EnsureServerAsync(serverId, cancellationToken);

        var take = ServerPaging.Normalize(limit);
        var position = ServerCursor.ParseOrThrow(cursor);

        IQueryable<ServerTerminalSession> query = position is { } p
            ? db.ServerTerminalSessions
                .FromSqlInterpolated($"""
                    SELECT * FROM server.terminal_sessions
                    WHERE server_id = {serverId} AND (opened_at, id) < ({p.Timestamp}, {p.Id})
                    """)
                .AsNoTracking()
            : db.ServerTerminalSessions.AsNoTracking();

        var rows = await query
            .Where(x => x.ServerId == serverId)
            .OrderByDescending(x => x.OpenedAt)
            .ThenByDescending(x => x.Id)
            .Take(take + 1)
            .ToListAsync(cancellationToken);

        var nextCursor = ServerPaging.NextCursor(rows, take, x => x.OpenedAt, x => x.Id);

        if (rows.Count > take)
        {
            rows.RemoveAt(take);
        }

        return new TerminalSessionListResponse(rows.Select(ToResponse).ToList(), nextCursor);
    }

    public async Task<(ServerTerminalSession Session, FileInfo File)> GetRecordingAsync(
        Guid serverId,
        Guid sessionId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var session = await db.ServerTerminalSessions
                          .AsNoTracking()
                          .FirstOrDefaultAsync(
                              x => x.Id == sessionId && x.ServerId == serverId,
                              cancellationToken)
                      ?? throw BusinessErrorException.NotFound("终端会话");

        var file = recordings.GetFile(serverId, sessionId)
                   ?? throw BusinessErrorException.NotFound("终端录制");

        await audit.WriteAsync(
            "server.terminal.replay",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new { session.Id, file.Length }),
            actor.IpAddress,
            cancellationToken);

        return (session, file);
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

    private static string ResolveShell(string? shell)
    {
        var value = (shell ?? string.Empty).Trim();
        return value.Length is 0 or > 100 ? "auto" : value;
    }

    /// <summary>容器 ID/名称只允许安全字符；空表示宿主终端。</summary>
    private static string? NormalizeContainerId(string? containerId)
    {
        var value = (containerId ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            return null;
        }

        if (value.Length > 128 || value.Any(x => !(char.IsAsciiLetterOrDigit(x) || x is '-' or '_' or '.' or ':' or '/')))
        {
            throw BusinessErrorException.InvalidField(
                "container_id_invalid",
                "containerId",
                "容器标识不合法。");
        }

        return value;
    }

    private static string? NormalizeContainerUser(string? user)
    {
        var value = (user ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            return null;
        }

        if (value.Length > 128 || value.Any(x => !(char.IsAsciiLetterOrDigit(x) || x is '-' or '_' or '.')))
        {
            throw BusinessErrorException.InvalidField(
                "container_user_invalid",
                "user",
                "容器用户不合法。");
        }

        return value;
    }

    private static TerminalSessionResponse ToResponse(ServerTerminalSession session)
        => new(
            session.Id,
            session.ServerId,
            session.Shell,
            session.ContainerId,
            session.ContainerUser,
            session.Status,
            session.Cols,
            session.Rows,
            session.OpenedByUserId,
            session.OpenedByName,
            session.OpenedAt,
            session.EndedAt,
            session.BytesRecorded,
            session.RecordingSha256,
            session.LastError,
            session.CloseReason);
}
