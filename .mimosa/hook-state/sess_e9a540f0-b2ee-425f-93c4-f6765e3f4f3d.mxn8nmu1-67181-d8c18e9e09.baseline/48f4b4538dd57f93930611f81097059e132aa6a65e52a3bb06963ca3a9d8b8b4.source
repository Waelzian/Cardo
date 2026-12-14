using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 大屏「一键拉黑」：把单个 IP 合并进该网关的全局 ip-restriction.blacklist，
/// 保存为待发布配置；不自动发布，避免把其他草稿一起推到数据面。
/// </summary>
public sealed class GatewayBlocklistService(
    CardoDbContext db,
    GlobalPluginService globalPlugins,
    AuditEventWriter audit)
{
    public const int MaxEntries = 1000;

    public async Task<BlocklistResult> AddAsync(
        Guid deploymentId,
        AddBlocklistRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var ip = NormalizeIp(request.Ip);

        var deployment = await db.GatewayDeployments
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == deploymentId && x.DeletedAt == null, cancellationToken)
            ?? throw BusinessErrorException.NotFound("网关部署");

        for (var attempt = 0; attempt < 2; attempt++)
        {
            var current = await globalPlugins.GetAsync(deploymentId, cancellationToken);
            var plugins = (JsonObject)current.Plugins.DeepClone();
            var restriction = plugins["ip-restriction"] as JsonObject;

            if (restriction is null)
            {
                restriction = new JsonObject();
                plugins["ip-restriction"] = restriction;
            }

            if (restriction["whitelist"] is JsonArray { Count: > 0 })
            {
                throw BusinessErrorException.Conflict(
                    "blocklist_conflict",
                    "该网关已配置 IP 白名单，不能同时写入黑名单；请先在全局插件中调整白名单。");
            }

            var blacklist = restriction["blacklist"] as JsonArray;
            if (blacklist is null)
            {
                blacklist = new JsonArray();
                restriction["blacklist"] = blacklist;
            }

            var existing = blacklist
                .Select(x => x?.GetValue<string>())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToHashSet(StringComparer.Ordinal);

            if (existing.Contains(ip))
            {
                return new BlocklistResult(false, ip, blacklist.Count, true);
            }

            if (blacklist.Count >= MaxEntries)
            {
                throw BusinessErrorException.Conflict(
                    "blocklist_full",
                    $"该网关黑名单已达 {MaxEntries} 条上限；请先在全局插件中清理不用的地址。");
            }

            blacklist.Add(ip);

            try
            {
                await globalPlugins.SaveAsync(
                    deploymentId,
                    new GlobalPluginUpsertRequest(plugins, current.Version, null),
                    actor,
                    cancellationToken);
            }
            catch (BusinessErrorException ex) when (
                ex.Code == "concurrency_conflict" && attempt == 0)
            {
                continue;
            }

            await audit.WriteAsync(
                "gateway.blocklist.add",
                actor.Id,
                actor.Name,
                "gateway_deployment",
                deployment.Id.ToString(),
                JsonSerializer.Serialize(new
                {
                    ip,
                    scope = "global",
                    plugin = "ip-restriction",
                    blacklist_count = blacklist.Count,
                    requires_publish = true,
                }),
                actor.IpAddress,
                cancellationToken);

            return new BlocklistResult(true, ip, blacklist.Count, true);
        }

        throw RowVersion.Conflict();
    }

    private static string NormalizeIp(string? value)
    {
        if (!IPAddress.TryParse(value?.Trim(), out var address))
        {
            throw BusinessErrorException.Invalid("invalid_ip", "请输入合法的 IPv4 或 IPv6 地址。");
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
        {
            throw BusinessErrorException.Invalid("invalid_ip", "不能拉黑未指定地址 0.0.0.0 或 ::。");
        }

        if (address.AddressFamily == AddressFamily.InterNetwork && address.GetAddressBytes()[0] >= 224)
        {
            throw BusinessErrorException.Invalid("invalid_ip", "不能拉黑组播或保留地址。");
        }

        if (address.IsIPv6Multicast)
        {
            throw BusinessErrorException.Invalid("invalid_ip", "不能拉黑 IPv6 组播地址。");
        }

        return address.ToString();
    }
}
