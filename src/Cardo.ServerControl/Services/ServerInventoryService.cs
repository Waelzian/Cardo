using System.Text.Json;
using Cardo.Agent.V1;
using Cardo.Data;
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
    ServerInventoryStore store)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<ServerInventoryResponse> GetAsync(Guid serverId, CancellationToken cancellationToken)
    {
        await EnsureServerAsync(serverId, cancellationToken);
        var snapshot = await store.GetAsync(serverId, cancellationToken);
        return ToResponse(serverId, snapshot);
    }

    public async Task<ServerInventoryResponse> RefreshAsync(
        Guid serverId,
        CancellationToken cancellationToken)
    {
        await EnsureServerAsync(serverId, cancellationToken);

        if (!hub.IsOnline(serverId))
        {
            throw new BusinessErrorException(409, "agent_offline", "服务器代理不在线。");
        }

        var requestId = Guid.NewGuid().ToString("N");
        var message = new ServerMessage
        {
            RefreshInventory = new RefreshInventory { RequestId = requestId },
        };

        var response = await hub.RequestAsync(serverId, requestId, message, cancellationToken);

        if (response.PayloadCase != AgentMessage.PayloadOneofCase.Inventory)
        {
            throw new BusinessErrorException(502, "agent_response_invalid", "代理返回了非预期的库存快照。");
        }

        await SaveAsync(serverId, response.Inventory, cancellationToken);
        var snapshot = await store.GetAsync(serverId, cancellationToken);
        return ToResponse(serverId, snapshot);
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
            return new ServerInventoryResponse(serverId, hub.IsOnline(serverId), null, [], [], null);
        }

        return new ServerInventoryResponse(
            serverId,
            hub.IsOnline(serverId),
            ServerTime.ToOffset(snapshot.CollectedAt),
            Deserialize<ServerServiceInfo>(snapshot.Services),
            Deserialize<ServerContainerInfo>(snapshot.Containers),
            snapshot.Error);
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
