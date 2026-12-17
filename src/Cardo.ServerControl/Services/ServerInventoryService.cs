using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>服务/容器快照：读取最新快照，或向在线代理请求刷新并等待落库。</summary>
public sealed class ServerInventoryService(
    CardoDbContext db,
    ServerAgentSessionHub hub,
    ServerAgentRuntimeStore runtime,
    ServerInventoryStore store,
    AuditEventWriter audit)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan RefreshTimeout = TimeSpan.FromSeconds(20);

    public async Task<ServerInventoryResponse> GetAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var serverStatus = await db.Servers
            .Where(x => x.Id == serverId && x.DeletedAt == null)
            .Select(x => x.Status)
            .FirstOrDefaultAsync(cancellationToken);

        if (serverStatus is null)
        {
            throw BusinessErrorException.NotFound("服务器");
        }

        var snapshot = await store.GetAsync(serverId, cancellationToken);
        var agent = await runtime.GetAsync(serverId, cancellationToken);
        var online = serverStatus == ServerStatuses.Active && agent?.IsOnline == true;
        return ToResponse(serverId, snapshot, online);
    }

    public async Task<ServerInventoryRefreshResponse> RefreshAsync(
        Guid serverId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var status = await db.Servers
            .Where(x => x.Id == serverId && x.DeletedAt == null)
            .Select(x => x.Status)
            .FirstOrDefaultAsync(cancellationToken);

        if (status is null)
        {
            throw BusinessErrorException.NotFound("服务器");
        }

        if (status != ServerStatuses.Active)
        {
            throw new BusinessErrorException(409, "server_disabled", "服务器已停用，禁止刷新库存。");
        }

        if (!hub.IsOnline(serverId))
        {
            throw new BusinessErrorException(409, "agent_offline", "服务器代理不在线。");
        }

        var requestId = Guid.NewGuid().ToString("N");
        var response = await hub.RequestAsync(
            serverId,
            requestId,
            new ServerMessage
            {
                RefreshInventory = new RefreshInventory { RequestId = requestId },
            },
            RefreshTimeout,
            cancellationToken);

        if (response.PayloadCase != AgentMessage.PayloadOneofCase.Inventory)
        {
            throw new BusinessErrorException(502, "agent_response_invalid", "代理返回了非预期的库存响应。");
        }

        // 手动刷新同时请求能力重新探测，结果由代理异步回报。
        hub.TrySend(serverId, new ServerMessage
        {
            RefreshCapabilities = new RefreshCapabilitiesRequest { RequestId = $"cap-{requestId}" },
        });

        if (!string.IsNullOrWhiteSpace(response.Inventory.Error))
        {
            await audit.WriteAsync(
                "server.inventory.refresh_failed",
                actor.Id,
                actor.Name,
                "server",
                serverId.ToString(),
                JsonSerializer.Serialize(new { requestId, error = response.Inventory.Error }),
                actor.IpAddress,
                cancellationToken,
                result: "failure");
            throw new BusinessErrorException(502, "inventory_refresh_failed", response.Inventory.Error);
        }

        await audit.WriteAsync(
            "server.inventory.refreshed",
            actor.Id,
            actor.Name,
            "server",
            serverId.ToString(),
            JsonSerializer.Serialize(new
            {
                requestId,
                services = response.Inventory.Services.Count,
                containers = response.Inventory.Containers.Count,
                error = response.Inventory.Error,
            }),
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

        var futureLimit = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds();
        var skewedFuture = inventory.CollectedAtUnix > futureLimit;
        var collectedAt = inventory.CollectedAtUnix > 0 && !skewedFuture
            ? DateTimeOffset.FromUnixTimeSeconds(inventory.CollectedAtUnix)
            : DateTimeOffset.UtcNow;
        var error = string.IsNullOrWhiteSpace(inventory.Error) ? null : inventory.Error;
        if (skewedFuture)
        {
            error = string.IsNullOrWhiteSpace(error) ? "agent_clock_skew" : $"{error}; agent_clock_skew";
        }

        await store.UpsertAsync(
            serverId,
            collectedAt,
            JsonSerializer.Serialize(services, JsonOptions),
            JsonSerializer.Serialize(containers, JsonOptions),
            error,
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
        ServerInventorySnapshotRow? snapshot,
        bool online)
    {
        if (snapshot is null)
        {
            return new ServerInventoryResponse(serverId, online, null, [], [], null, false);
        }

        return new ServerInventoryResponse(
            serverId,
            online,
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
