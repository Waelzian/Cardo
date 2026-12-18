using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

public sealed partial class TerminalSessionService
{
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
}
