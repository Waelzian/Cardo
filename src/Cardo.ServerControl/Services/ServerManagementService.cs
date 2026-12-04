using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Security;
using Cardo.ServerControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>服务器管理面：增删改查、入网 token 与代理证书撤销。</summary>
public sealed class ServerManagementService(
    CardoDbContext db,
    ServerAgentRuntimeStore runtime,
    ServerAgentCertificateService certificates,
    ServerAgentSessionHub hub,
    AuditEventWriter audit,
    IClock clock,
    IEnumerable<INodeDeletionGuard> deletionGuards)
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

        if (query.EnvironmentId is { } environmentId)
        {
            servers = servers.Where(x => x.EnvironmentId == environmentId);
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

    public async Task<ServerResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await GetEntityAsync(id, cancellationToken);
        var agent = await runtime.GetAsync(id, cancellationToken);
        return ToResponse(row, agent);
    }

    /// <summary>当前有效的代理客户端证书；尚未入网时返回 <c>null</c>。</summary>
    public async Task<ServerAgentCertificateResponse?> GetCertificateAsync(
        Guid id,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await GetEntityAsync(id, cancellationToken);

        var row = await db.ServerAgentCertificates
            .AsNoTracking()
            .Where(x => x.ServerId == id && x.RevokedAt == null)
            .OrderByDescending(x => x.IssuedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        await audit.WriteAsync(
            "server.agent.certificate_read",
            actor.Id,
            actor.Name,
            "server",
            id.ToString(),
            JsonSerializer.Serialize(new { row.Serial, row.ExpiresAt }),
            actor.IpAddress,
            cancellationToken);

        return new ServerAgentCertificateResponse(
            row.Serial,
            row.PreviousSerial,
            row.IssuedAt,
            row.ExpiresAt);
    }

    public async Task<ServerResponse> CreateAsync(
        CreateServerRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var name = RequireName(request.Name);
        await EnsureNameAvailableAsync(name, null, cancellationToken);
        await EnsureEnvironmentExistsAsync(request.EnvironmentId, cancellationToken);

        var now = clock.UtcNow;
        var server = new ServerNode
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            Hostname = Trim(request.Hostname, 255),
            DisplayAddress = Trim(request.DisplayAddress, 255),
            EnvironmentId = request.EnvironmentId,
            Tags = ToJson(request.Tags),
            ReadOnly = request.ReadOnly ?? true,
            MaintenanceMode = request.MaintenanceMode ?? false,
            FilesEnabled = request.FilesEnabled ?? false,
            TerminalEnabled = request.TerminalEnabled ?? false,
            ApprovalActions = ToJson(DefaultApprovals(request.ApprovalActions)),
            Status = ServerStatuses.Active,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.Servers.Add(server);

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "server.created",
                actor.Id,
                actor.Name,
                "server",
                server.Id.ToString(),
                JsonSerializer.Serialize(new { server.Name }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("server_name_conflict", $"服务器名称 {name} 已存在。");
        }

        return ToResponse(server, null);
    }

    public async Task<ServerResponse> UpdateAsync(
        Guid id,
        UpdateServerRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await GetEntityAsync(id, cancellationToken);
        var name = RequireName(request.Name);
        await EnsureNameAvailableAsync(name, id, cancellationToken);
        await EnsureEnvironmentExistsAsync(request.EnvironmentId, cancellationToken);

        if (!ServerStatuses.IsValid(request.Status))
        {
            throw BusinessErrorException.Invalid("validation_failed", "服务器状态不合法。");
        }

        var previous = new
        {
            server.Name,
            server.Hostname,
            server.DisplayAddress,
            server.EnvironmentId,
            server.Tags,
            server.ReadOnly,
            server.MaintenanceMode,
            server.FilesEnabled,
            server.TerminalEnabled,
            server.ApprovalActions,
            server.Status,
        };

        server.Name = name;
        server.Hostname = Trim(request.Hostname, 255);
        server.DisplayAddress = Trim(request.DisplayAddress, 255);
        server.EnvironmentId = request.EnvironmentId;
        server.Tags = ToJson(request.Tags);
        server.ReadOnly = request.ReadOnly;
        server.MaintenanceMode = request.MaintenanceMode;
        server.FilesEnabled = request.FilesEnabled;
        server.TerminalEnabled = request.TerminalEnabled;
        server.ApprovalActions = ToJson(DefaultApprovals(request.ApprovalActions));
        server.Status = request.Status;
        server.UpdatedAt = clock.UtcNow;

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            var beforeJson = JsonSerializer.Serialize(previous);
            var afterJson = JsonSerializer.Serialize(new
            {
                server.Name,
                server.Hostname,
                server.DisplayAddress,
                server.EnvironmentId,
                server.Tags,
                server.ReadOnly,
                server.MaintenanceMode,
                server.FilesEnabled,
                server.TerminalEnabled,
                server.ApprovalActions,
                server.Status,
            });

            await audit.WriteAsync(
                "server.updated",
                actor.Id,
                actor.Name,
                "server",
                server.Id.ToString(),
                JsonSerializer.Serialize(new
                {
                    before = previous,
                    after = new
                    {
                        server.Name,
                        server.Hostname,
                        server.DisplayAddress,
                        server.EnvironmentId,
                        server.Tags,
                        server.ReadOnly,
                        server.MaintenanceMode,
                        server.FilesEnabled,
                        server.TerminalEnabled,
                        server.ApprovalActions,
                        server.Status,
                    },
                }),
                actor.IpAddress,
                cancellationToken,
                beforeHash: Hash(beforeJson),
                afterHash: Hash(afterJson));

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("server_name_conflict", $"服务器名称 {name} 已存在。");
        }

        if (previous.Status != ServerStatuses.Disabled && server.Status == ServerStatuses.Disabled)
        {
            // 停用：立即断开在线会话并置离线；证书保留，重新启用后代理按退避自动重连。
            hub.Disconnect(server.Id, "server_disabled");
            await runtime.MarkOfflineAsync(id, "server disabled", cancellationToken);
        }

        var configChanged = previous.ReadOnly != server.ReadOnly
                            || previous.FilesEnabled != server.FilesEnabled
                            || previous.TerminalEnabled != server.TerminalEnabled
                            || previous.Status != server.Status;

        if (configChanged && server.Status == ServerStatuses.Active)
        {
            // 能力/只读变更实时下发，无需重连；版本取 UpdatedAt 毫秒值，跨重连单调递增。
            var version = Math.Max(1UL, (ulong)server.UpdatedAt.ToUnixTimeMilliseconds());

            hub.TrySend(server.Id, new ServerMessage
            {
                SessionConfigUpdate = new SessionConfigUpdate
                {
                    ReadOnly = server.ReadOnly,
                    FilesEnabled = server.FilesEnabled,
                    TerminalEnabled = server.TerminalEnabled,
                    ConfigVersion = version,
                },
            });
        }

        var agent = await runtime.GetAsync(id, cancellationToken);
        return ToResponse(server, agent);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var server = await GetEntityAsync(id, cancellationToken);

        foreach (var guard in deletionGuards)
        {
            await guard.EnsureCanDeleteAsync(id, cancellationToken);
        }

        var now = clock.UtcNow;

        server.DeletedAt = now;
        server.UpdatedAt = now;

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "server.deleted",
                actor.Id,
                actor.Name,
                "server",
                server.Id.ToString(),
                JsonSerializer.Serialize(new { server.Name }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        await certificates.RevokeAsync(id, cancellationToken);
        await hub.TerminateAsync(id, "server_deleted", cancellationToken);
        await runtime.MarkOfflineAsync(id, "server deleted", cancellationToken);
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

    private async Task EnsureEnvironmentExistsAsync(
        Guid? environmentId,
        CancellationToken cancellationToken)
    {
        if (environmentId is null)
        {
            return;
        }

        var exists = await db.ControlEnvironments.AnyAsync(
            x => x.Id == environmentId && x.DeletedAt == null,
            cancellationToken);

        if (!exists)
        {
            throw BusinessErrorException.NotFound("环境");
        }
    }

    private static ServerResponse ToResponse(
        ServerNode server,
        ServerAgentSnapshot? agent)
    {
        var status = agent is null
            ? null
            : new ServerAgentStatusResponse(
                !agent.IsOnline
                    ? "offline"
                    : string.IsNullOrWhiteSpace(agent.LastError) ? "online" : "degraded",
                agent.AgentVersion,
                agent.Os,
                agent.Arch,
                agent.Kernel,
                agent.CpuCores,
                agent.MemoryTotalBytes,
                agent.HostInstance,
                ServerTime.ToOffset(agent.ConnectedAt),
                ServerTime.ToOffset(agent.LastHeartbeatAt),
                agent.LastError,
                agent.ReportIntervalSeconds,
                ServerCommandSupport.ReadList(agent.FilesRoots),
                agent.DockerAvailable,
                agent.DockerVersion,
                agent.DockerApiVersion,
                agent.DockerOs);

        return new ServerResponse(
            server.Id,
            server.Name,
            server.Hostname,
            server.DisplayAddress,
            server.EnvironmentId,
            FromJson(server.Tags),
            server.ReadOnly,
            server.MaintenanceMode,
            server.FilesEnabled,
            server.TerminalEnabled,
            FromJson(server.ApprovalActions),
            server.Status,
            server.CreatedAt,
            server.UpdatedAt,
            status);
    }

    private static string RequireName(string? value)
    {
        var name = (value ?? string.Empty).Trim();

        if (name.Length is 0 or > 100)
        {
            throw BusinessErrorException.InvalidField(
                "server_name_invalid",
                "name",
                "服务器名称长度必须在 1 到 100 之间。");
        }

        return name;
    }

    /// <summary>转义 ILIKE 通配符，避免用户输入的 % 与 _ 变成模糊匹配。</summary>
    private static string EscapeLike(string value)
        => value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);

    private static string Hash(string value)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static string? Trim(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    /// <summary>省略审批动作时使用推荐默认值；显式空数组表示全部免审批，不得回退。</summary>
    private static IReadOnlyList<string> DefaultApprovals(IReadOnlyList<string>? values)
        => values ?? ServerActions.DefaultApprovals;

    private static string ToJson(IReadOnlyList<string>? values)
        => JsonSerializer.Serialize(values ?? []);

    private static IReadOnlyList<string> FromJson(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<string[]>(value) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
