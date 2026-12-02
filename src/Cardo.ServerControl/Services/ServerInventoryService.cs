using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>服务/容器快照：读取最新快照，或向在线代理请求刷新并落库。</summary>
public sealed class ServerInventoryService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    ServerInventoryStore store,
    AuditEventWriter audit)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<ServerInventoryResponse> GetAsync(Guid serverId, CancellationToken cancellationToken)
    {
        await EnsureServerAsync(serverId, cancellationToken);
        var snapshot = await store.GetAsync(serverId, cancellationToken);
        return ToResponse(serverId, snapshot);
    }

    public async Task<ServerInventoryRefreshResponse> RefreshAsync(
        Guid serverId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await EnsureServerAsync(serverId, cancellationToken);

        if (!hub.IsOnline(serverId))
        {
            throw new BusinessErrorException(409, "agent_offline", "服务器代理不在线。");
        }

        var requestId = Guid.NewGuid().ToString("N");

        await hub.SendAsync(serverId, new ServerMessage
        {
            RefreshInventory = new RefreshInventory { RequestId = requestId },
        }, cancellationToken);

        await audit.WriteAsync(
            "server.inventory.refreshed",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new { requestId }),
            actor.IpAddress,
            cancellationToken);

        return new ServerInventoryRefreshResponse(requestId);
    }

    public async Task SaveAsync(
        Guid serverId,
        InventorySnapshot inventory,
        CancellationToken cancellationToken)
    {
        var services = inventory.Services.Select(x => new ServerServiceInfo(
            x.Name,
            x.DisplayName,
            x.Status,
            x.Description));

        var containers = inventory.Containers.Select(x => new ServerContainerInfo(
            x.Id,
            x.Name,
            x.Image,
            x.State,
            x.Status,
            x.CreatedAt));

        var collectedAt = inventory.CollectedAtUnix > 0
            ? DateTimeOffset.FromUnixTimeSeconds(inventory.CollectedAtUnix)
            : DateTimeOffset.UtcNow;

        await store.UpsertAsync(
            serverId,
            collectedAt,
            JsonSerializer.Serialize(services, JsonOptions),
            JsonSerializer.Serialize(containers, JsonOptions),
            string.IsNullOrWhiteSpace(inventory.Error) ? null : inventory.Error,
            inventory.Truncated,
            cancellationToken);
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

    private ServerInventoryResponse ToResponse(
        Guid serverId,
        ServerInventorySnapshotRow? snapshot)
    {
        if (snapshot is null)
        {
            return new ServerInventoryResponse(serverId, hub.IsOnline(serverId), null, [], [], null, false);
        }

        return new ServerInventoryResponse(
            serverId,
            hub.IsOnline(serverId),
            ServerTime.ToOffset(snapshot.CollectedAt),
            Deserialize<ServerServiceInfo>(snapshot.Services),
            Deserialize<ServerContainerInfo>(snapshot.Containers),
            snapshot.Error,
            snapshot.Truncated);
    }

    private static IReadOnlyList<T> Deserialize<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<T>>(json, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
