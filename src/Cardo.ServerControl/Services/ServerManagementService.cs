using System.Text.Json;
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
    IOptions<ServerOptions> options,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<ServerListResponse> ListAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Servers
            .AsNoTracking()
            .Where(x => x.DeletedAt == null)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var agents = await runtime.GetManyAsync(
            rows.Select(x => x.Id).ToArray(),
            cancellationToken);

        var offlineAfter = clock.UtcNow.AddSeconds(-options.Value.OfflineAfterSeconds);

        return new ServerListResponse(
            rows.Select(x => ToResponse(x, agents.GetValueOrDefault(x.Id), offlineAfter)).ToList());
    }

    public async Task<ServerResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await GetEntityAsync(id, cancellationToken);
        var agent = await runtime.GetAsync(id, cancellationToken);
        var offlineAfter = clock.UtcNow.AddSeconds(-options.Value.OfflineAfterSeconds);
        return ToResponse(row, agent, offlineAfter);
    }

    /// <summary>当前有效的代理客户端证书；尚未入网时返回 <c>null</c>。</summary>
    public async Task<ServerAgentCertificateResponse?> GetCertificateAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        await GetEntityAsync(id, cancellationToken);

        var row = await db.ServerAgentCertificates
            .AsNoTracking()
            .Where(x => x.ServerId == id && x.RevokedAt == null)
            .OrderByDescending(x => x.IssuedAt)
            .FirstOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new ServerAgentCertificateResponse(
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
            ReadOnly = request.ReadOnly,
            AllowedRoots = ToJson(request.AllowedRoots),
            ApprovalActions = ToJson(request.ApprovalActions),
            Status = ServerStatuses.Active,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.Servers.Add(server);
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

        return ToResponse(server, null, now.AddSeconds(-options.Value.OfflineAfterSeconds));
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
            throw BusinessErrorException.Invalid("server_status_invalid", "服务器状态不合法。");
        }

        server.Name = name;
        server.Hostname = Trim(request.Hostname, 255);
        server.DisplayAddress = Trim(request.DisplayAddress, 255);
        server.EnvironmentId = request.EnvironmentId;
        server.Tags = ToJson(request.Tags);
        server.ReadOnly = request.ReadOnly;
        server.AllowedRoots = ToJson(request.AllowedRoots);
        server.ApprovalActions = ToJson(request.ApprovalActions);
        server.Status = request.Status;
        server.UpdatedAt = clock.UtcNow;

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "server.updated",
            actor.Id,
            actor.Name,
            "server",
            server.Id.ToString(),
            JsonSerializer.Serialize(new { server.Name, server.Status }),
            actor.IpAddress,
            cancellationToken);

        var agent = await runtime.GetAsync(id, cancellationToken);
        return ToResponse(server, agent, clock.UtcNow.AddSeconds(-options.Value.OfflineAfterSeconds));
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var server = await GetEntityAsync(id, cancellationToken);
        var now = clock.UtcNow;

        server.DeletedAt = now;
        server.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        await certificates.RevokeAsync(id, cancellationToken);
        await runtime.MarkOfflineAsync(id, "server deleted", cancellationToken);

        await audit.WriteAsync(
            "server.deleted",
            actor.Id,
            actor.Name,
            "server",
            server.Id.ToString(),
            JsonSerializer.Serialize(new { server.Name }),
            actor.IpAddress,
            cancellationToken);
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
        ServerAgentSnapshot? agent,
        DateTimeOffset offlineAfter)
    {
        var online = agent?.LastHeartbeatAt is { } heartbeat && heartbeat >= offlineAfter;

        var status = agent is null
            ? null
            : new ServerAgentStatusResponse(
                online ? "online" : "offline",
                agent.AgentVersion,
                agent.Os,
                agent.Arch,
                agent.Kernel,
                agent.CpuCores,
                agent.MemoryTotalBytes,
                agent.HostInstance,
                agent.ConnectedAt,
                agent.LastHeartbeatAt,
                agent.LastError);

        return new ServerResponse(
            server.Id,
            server.Name,
            server.Hostname,
            server.DisplayAddress,
            server.EnvironmentId,
            FromJson(server.Tags),
            server.ReadOnly,
            FromJson(server.AllowedRoots),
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

    private static string? Trim(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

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
