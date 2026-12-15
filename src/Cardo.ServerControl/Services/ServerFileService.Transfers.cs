using System.Text;
using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using static Cardo.ServerControl.Services.ServerFileSupport;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerFileService
{
    public async Task<ServerFileTransferListResponse> ListTransfersAsync(
        Guid serverId,
        int? limit,
        string? cursor,
        string? status,
        DateTimeOffset? since,
        DateTimeOffset? until,
        CancellationToken cancellationToken)
    {
        await RequireServerAsync(db, serverId, cancellationToken);

        var take = ServerPaging.Normalize(limit, ServerPaging.MaxTransferLimit);
        var position = ServerCursor.ParseOrThrow(cursor);

        IQueryable<ServerFileTransfer> query = position is { } p
            ? db.ServerFileTransfers
                .FromSqlInterpolated($"""
                    SELECT * FROM server.file_transfers
                    WHERE server_id = {serverId} AND (started_at, id) < ({p.Timestamp}, {p.Id})
                    """)
                .AsNoTracking()
            : db.ServerFileTransfers.AsNoTracking();

        query = query.Where(x => x.ServerId == serverId);

        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(x => x.Status == status);
        }

        if (since is { } from)
        {
            query = query.Where(x => x.StartedAt >= from);
        }

        if (until is { } to)
        {
            query = query.Where(x => x.StartedAt <= to);
        }

        var rows = await query
            .OrderByDescending(x => x.StartedAt)
            .ThenByDescending(x => x.Id)
            .Take(take + 1)
            .ToListAsync(cancellationToken);

        var nextCursor = ServerPaging.NextCursor(rows, take, x => x.StartedAt, x => x.Id);

        if (rows.Count > take)
        {
            rows.RemoveAt(take);
        }

        return new ServerFileTransferListResponse(
            rows.Select(ToResponse).ToList(),
            nextCursor);
    }
}
