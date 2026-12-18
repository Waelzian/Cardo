using System.Text.Json;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.ServerControl.Contracts;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Apps.Services;

/// <summary>应用放置：单节点手动选择或按标签选择，过滤 OS/架构/Docker/维护状态。</summary>
public sealed class AppPlacementService(
    INodeDirectory nodes,
    IEnvironmentContext envContext,
    CardoDbContext db)
{
    public async Task<AppPlacementResponse> ListAsync(
        IReadOnlyList<string> tags,
        string runtime,
        IReadOnlyList<string>? requiredArch,
        CancellationToken cancellationToken)
    {
        var candidates = await nodes.ListPlacementCandidatesAsync(tags, cancellationToken);
        if (envContext.IsResolved && !envContext.IsPlatformAdmin)
        {
            var grantedIds = await GrantedNodeIdsAsync(cancellationToken);
            candidates = candidates.Where(x => grantedIds.Contains(x.Id)).ToList();
        }

        var counts = await DeploymentCountsAsync(cancellationToken);

        var items = candidates
            .Select(node =>
            {
                var reasons = Evaluate(node, tags, runtime, requiredArch);
                return ToContract(node, counts.GetValueOrDefault(node.Id), reasons);
            })
            .ToList();

        return new AppPlacementResponse(items);
    }

    /// <summary>
    /// 解析目标节点。手动模式校验指定节点；标签模式在所有合格节点里选部署数最少的一台。
    /// 返回节点与应用清单约束无关的事实；架构/标签约束由部署服务继续校验。
    /// </summary>
    public async Task<AppNodePlacement> ResolveAsync(
        string mode,
        Guid? nodeId,
        IReadOnlyList<string> tags,
        string runtime,
        IReadOnlyList<string>? requiredArch,
        CancellationToken cancellationToken)
    {
        if (string.Equals(mode, AppPlacementModes.Node, StringComparison.Ordinal))
        {
            if (nodeId is null)
            {
                throw BusinessErrorException.Invalid("node_required", "手动放置必须选择节点。");
            }

            var node = await nodes.GetNodeAsync(nodeId.Value, cancellationToken)
                       ?? throw BusinessErrorException.NotFound("节点");
            if (envContext.IsResolved
                && !envContext.IsPlatformAdmin
                && !await db.NodeEnvironmentGrants.AnyAsync(
                    x => x.NodeId == node.Id && x.EnvironmentId == envContext.EnvironmentId,
                    cancellationToken))
            {
                throw BusinessErrorException.Forbidden("node_grant_required", "当前环境尚未获得该节点的部署授权。");
            }

            var reasons = Evaluate(node, tags, runtime, requiredArch);
            if (reasons.Count > 0)
            {
                throw BusinessErrorException.ConflictWithDetails(
                    "node_not_eligible",
                    "所选节点不满足应用部署条件。",
                    new Dictionary<string, object?> { ["reasons"] = reasons });
            }

            return node;
        }

        if (!string.Equals(mode, AppPlacementModes.Labels, StringComparison.Ordinal))
        {
            throw BusinessErrorException.Invalid("invalid_placement_mode", "放置方式只能是 node 或 labels。");
        }

        var candidates = await nodes.ListPlacementCandidatesAsync(tags, cancellationToken);
        if (envContext.IsResolved && !envContext.IsPlatformAdmin)
        {
            var grantedIds = await GrantedNodeIdsAsync(cancellationToken);
            candidates = candidates.Where(x => grantedIds.Contains(x.Id)).ToList();
        }

        var counts = await DeploymentCountsAsync(cancellationToken);
        var eligible = candidates
            .Where(x => Evaluate(x, tags, runtime, requiredArch).Count == 0)
            .OrderBy(x => counts.GetValueOrDefault(x.Id))
            .ThenBy(x => x.Name, StringComparer.Ordinal)
            .FirstOrDefault();

        if (eligible is null)
        {
            throw BusinessErrorException.Conflict(
                "node_not_eligible",
                "没有满足标签与运行时条件的节点。");
        }

        return eligible;
    }

    private async Task<HashSet<Guid>> GrantedNodeIdsAsync(CancellationToken cancellationToken)
        => (await db.NodeEnvironmentGrants
                .AsNoTracking()
                .Where(x => x.EnvironmentId == envContext.EnvironmentId)
                .Select(x => x.NodeId)
                .ToListAsync(cancellationToken))
            .ToHashSet();

    public static IReadOnlyList<string> Evaluate(
        AppNodePlacement node,
        IReadOnlyList<string> requiredTags,
        string runtime = "container",
        IReadOnlyList<string>? requiredArch = null)
    {
        var isProcess = string.Equals(runtime, "process", StringComparison.OrdinalIgnoreCase);
        var reasons = new List<string>();

        if (!node.Online)
        {
            reasons.Add("节点离线");
        }

        if (node.MaintenanceMode)
        {
            reasons.Add("节点处于维护状态");
        }

        if (node.ReadOnly)
        {
            reasons.Add("节点处于只读模式");
        }

        if (isProcess)
        {
            if (node.Os is not ("linux" or "windows"))
            {
                reasons.Add("原生程序只支持 Linux 或 Windows 节点");
            }
        }
        else if (!string.Equals(node.Os, "linux", StringComparison.OrdinalIgnoreCase))
        {
            reasons.Add("容器运行时只支持 Linux 节点");
        }

        if (requiredArch is { Count: > 0 }
            && (string.IsNullOrWhiteSpace(node.Arch)
                || !requiredArch.Contains(node.Arch, StringComparer.OrdinalIgnoreCase)))
        {
            reasons.Add($"节点架构 {node.Arch ?? "未知"} 不在应用支持范围");
        }

        if (!isProcess && !node.DockerAvailable)
        {
            reasons.Add("Docker Engine API 不可用");
        }

        var capability = isProcess ? "process-deploy" : "app-deploy";
        if (!ReadStringArray(node.Capabilities).Contains(capability, StringComparer.OrdinalIgnoreCase))
        {
            reasons.Add($"Agent 未声明 {capability} 能力");
        }

        var nodeTags = ReadStringArray(node.Tags);
        foreach (var tag in requiredTags)
        {
            if (!nodeTags.Contains(tag, StringComparer.Ordinal))
            {
                reasons.Add($"缺少标签 {tag}");
            }
        }

        return reasons;
    }

    public static IReadOnlyList<string> ReadStringArray(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private async Task<Dictionary<Guid, int>> DeploymentCountsAsync(CancellationToken cancellationToken)
        => await db.AppDeployments
            .AsNoTracking()
            .Where(x => x.DeletedAt == null && x.Status != Data.Entities.AppDeploymentStatuses.Removed)
            .GroupBy(x => x.NodeId)
            .Select(x => new { NodeId = x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.NodeId, x => x.Count, cancellationToken);

    private static AppPlacementNode ToContract(
        AppNodePlacement node,
        int deploymentCount,
        IReadOnlyList<string> reasons)
        => new(
            node.Id,
            node.Name,
            node.Online,
            node.MaintenanceMode,
            node.Os,
            node.Arch,
            node.CpuCores,
            node.MemoryBytes,
            node.DockerAvailable,
            node.DockerVersion,
            ReadStringArray(node.Capabilities).Contains("app-deploy", StringComparer.OrdinalIgnoreCase),
            ReadStringArray(node.Capabilities).Contains("process-deploy", StringComparer.OrdinalIgnoreCase),
            ReadStringArray(node.Tags),
            deploymentCount,
            reasons.Count == 0,
            reasons);
}
