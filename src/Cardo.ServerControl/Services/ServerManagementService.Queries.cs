using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>服务器列表、详情与名称唯一性校验。</summary>
public sealed partial class ServerManagementService
{
    public async Task<ServerListResponse> ListAsync(
        ServerListQuery query,
        CancellationToken cancellationToken)
    {
        var limit = ServerPaging.Normalize(query.Limit);
        var cursor = ServerCursor.ParseOrThrow(query.Cursor);

        var servers = cursor is { } position
            ? db.Servers
                .FromSqlInterpolated($"""
                    SELECT * FROM server.servers
                    WHERE (created_at, id) < ({position.Timestamp}, {position.Id})
                    """)
                .AsNoTracking()
                .Where(x => x.DeletedAt == null)
            : db.Servers.AsNoTracking().Where(x => x.DeletedAt == null);

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            if (!ServerStatuses.IsValid(query.Status))
            {
                throw BusinessErrorException.Invalid("validation_failed", "服务器状态过滤值不合法。");
            }

            servers = servers.Where(x => x.Status == query.Status);
        }

        if (!string.IsNullOrWhiteSpace(query.Tag))
        {
            var tag = JsonSerializer.Serialize(new[] { query.Tag.Trim() });
            servers = servers.Where(x => EF.Functions.JsonContains(x.Tags, tag));
        }

        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var pattern = $"%{EscapeLike(query.Q.Trim())}%";
            var tagJson = JsonSerializer.Serialize(new[] { query.Q.Trim() });

            servers = servers.Where(x =>
                EF.Functions.ILike(x.Name, pattern, "\\")
                || (x.Hostname != null && EF.Functions.ILike(x.Hostname, pattern, "\\"))
                || (x.DisplayAddress != null && EF.Functions.ILike(x.DisplayAddress, pattern, "\\"))
                || (x.PrivateIp != null && EF.Functions.ILike(x.PrivateIp, pattern, "\\"))
                || (x.TunnelIp != null && EF.Functions.ILike(x.TunnelIp, pattern, "\\"))
                || (x.PublicIp != null && EF.Functions.ILike(x.PublicIp, pattern, "\\"))
                || EF.Functions.JsonContains(x.Tags, tagJson));
        }

        var rows = await servers
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Take(limit + 1)
            .ToListAsync(cancellationToken);

        var nextCursor = ServerPaging.NextCursor(rows, limit, x => x.CreatedAt, x => x.Id);

        if (rows.Count > limit)
        {
            rows.RemoveAt(limit);
        }

        var agents = await runtime.GetManyAsync(
            rows.Select(x => x.Id).ToArray(),
            cancellationToken);

        return new ServerListResponse(
            rows.Select(x => ToResponse(x, agents.GetValueOrDefault(x.Id))).ToList(),
            nextCursor);
    }

    public Task<ServerSummaryResponse> GetSummaryAsync(CancellationToken cancellationToken)
        => runtime.GetSummaryAsync(cancellationToken);

    public async Task<ServerResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await GetEntityAsync(id, cancellationToken);
        var agent = await runtime.GetAsync(id, cancellationToken);
        return ToResponse(row, agent);
    }

    private async Task<ServerNode> GetEntityAsync(Guid id, CancellationToken cancellationToken)
        => await db.Servers.FirstOrDefaultAsync(
               x => x.Id == id && x.DeletedAt == null,
               cancellationToken)
           ?? throw BusinessErrorException.NotFound("服务器");

    private async Task EnsureNameAvailableAsync(
        string name,
        Guid? excludeId,
        CancellationToken cancellationToken)
    {
        var exists = await db.Servers.AnyAsync(
            x => x.DeletedAt == null && x.Name == name && x.Id != excludeId,
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("server_name_conflict", $"服务器名称 {name} 已存在。");
        }
    }

    /// <summary>转义 ILIKE 通配符，避免用户输入的 % 与 _ 变成模糊匹配。</summary>
    private static string EscapeLike(string value)
        => value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
}
