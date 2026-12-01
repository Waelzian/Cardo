using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>Web 终端会话：只读/在线校验、ticket 签发、列表与录制读取。</summary>
public sealed class TerminalSessionService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    TerminalTicketStore tickets,
    TerminalRecordingService recordings,
    AuditEventWriter audit,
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
            throw BusinessErrorException.Invalid("server_disabled", "服务器已停用，禁止打开终端。");
        }

        if (server.ReadOnly)
        {
            throw BusinessErrorException.Invalid("server_read_only", "服务器处于只读模式，禁止打开终端。");
        }

        if (!hub.IsOnline(serverId))
        {
            throw new BusinessErrorException(409, "agent_offline", "服务器代理不在线。");
        }

        var now = clock.UtcNow;
        var session = new ServerTerminalSession
        {
            Id = Guid.CreateVersion7(),
            ServerId = serverId,
            Shell = ResolveShell(request.Shell),
            Status = ServerTerminalStatuses.Open,
            Cols = Math.Clamp(request.Cols ?? 120, 20, 500),
            Rows = Math.Clamp(request.Rows ?? 32, 5, 200),
            OpenedByUserId = actor.Id,
            OpenedByName = ServerCommandSupport.Trim(actor.Name, 128),
            OpenedAt = now,
        };

        db.ServerTerminalSessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);

        var (ticket, value) = tickets.Issue(serverId, session.Id, actor.Id, actor.Name);

        await audit.WriteAsync(
            "server.terminal.open",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new { session.Id, session.Shell, session.Cols, session.Rows }),
            actor.IpAddress,
            cancellationToken);

        var url = $"/api/servers/{serverId}/terminal-sessions/{session.Id}/ws?ticket={ticket}";
        return new TerminalTicketResponse(session.Id, url, ticket, value.ExpiresAt);
    }

    public async Task<TerminalSessionListResponse> ListAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        await EnsureServerAsync(serverId, cancellationToken);

        var rows = await db.ServerTerminalSessions
            .AsNoTracking()
            .Where(x => x.ServerId == serverId)
            .OrderByDescending(x => x.OpenedAt)
            .Take(100)
            .ToListAsync(cancellationToken);

        return new TerminalSessionListResponse(rows.Select(ToResponse).ToList());
    }

    public async Task<(ServerTerminalSession Session, byte[] Content)> GetRecordingAsync(
        Guid serverId,
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var session = await db.ServerTerminalSessions
                          .AsNoTracking()
                          .FirstOrDefaultAsync(
                              x => x.Id == sessionId && x.ServerId == serverId,
                              cancellationToken)
                      ?? throw BusinessErrorException.NotFound("终端会话");

        var content = await recordings.ReadAsync(serverId, sessionId, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("终端录制");

        return (session, content);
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

    private static TerminalSessionResponse ToResponse(ServerTerminalSession session)
        => new(
            session.Id,
            session.ServerId,
            session.Shell,
            session.Status,
            session.Cols,
            session.Rows,
            session.OpenedByUserId,
            session.OpenedByName,
            session.OpenedAt,
            session.EndedAt,
            session.BytesRecorded,
            session.RecordingSha256,
            session.LastError);
}
