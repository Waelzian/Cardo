using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class StreamProfileTargetPlanner
{
    private void ValidateRange(
        GatewayInstance instance,
        GatewayRuntimeCapability runtime,
        GatewayRuntimeManifest manifest,
        IReadOnlyList<StreamListenerRequest> listeners)
    {
        if (listeners.Count == 0)
        {
            return;
        }

        var start = instance.StreamPortRangeStart ?? runtime.StreamPortRangeStart;
        var end = instance.StreamPortRangeEnd ?? runtime.StreamPortRangeEnd;

        if (start is null || end is null || end < start)
        {
            if (manifest.SchemaVersion >= 2)
            {
                throw BusinessErrorException.ConflictWithDetails(
                    GatewayRuntimeReasonCodes.PortRangeMissing,
                    $"实例 {instance.Name} 未声明四层端口段；请先在实例设置中填写端口段并重新部署。",
                    new Dictionary<string, object?>
                    {
                        ["instance"] = instance.Name,
                        ["instanceId"] = instance.Id,
                        ["reasonCode"] = GatewayRuntimeReasonCodes.PortRangeMissing,
                        ["remediation"] = "在实例表单中声明四层端口段（例如 9100-9199）并重新部署。",
                    });
            }

            // v1 代理没有端口段信息，保留一个发布周期的兼容。
            return;
        }

        var outside = listeners
            .Select(x => x.Port)
            .Distinct()
            .Where(port => port < start || port > end)
            .ToList();

        if (outside.Count > 0)
        {
            throw BusinessErrorException.ConflictWithDetails(
                GatewayRuntimeReasonCodes.PortOutOfRange,
                $"实例 {instance.Name} 的监听端口超出声明段 {start}-{end}。",
                new Dictionary<string, object?>
                {
                    ["instance"] = instance.Name,
                    ["ports"] = outside,
                    ["range"] = new[] { start, end },
                });
        }

        if (manifest.PortMappings.Count == 0)
        {
            throw BusinessErrorException.ConflictWithDetails(
                GatewayRuntimeReasonCodes.PortNotPublished,
                $"实例 {instance.Name} 未上报已发布端口；请确认编排发布了端口段。",
                new Dictionary<string, object?>
                {
                    ["instance"] = instance.Name,
                    ["ports"] = listeners.Select(x => x.Port).Distinct().ToList(),
                });
        }

        var missing = listeners
            .Select(x => new
            {
                Protocol = string.IsNullOrWhiteSpace(x.Protocol) ? "tcp" : x.Protocol,
                x.Port,
            })
            .Distinct()
            .Where(x => manifest.FindMapping(x.Port, x.Protocol) is null)
            .Select(x => $"{x.Protocol}/{x.Port}")
            .Distinct()
            .ToList();

        if (missing.Count > 0)
        {
            throw BusinessErrorException.ConflictWithDetails(
                GatewayRuntimeReasonCodes.PortNotPublished,
                $"实例 {instance.Name} 未发布监听端口；代理不会重建容器，请扩容端口段并重新部署。",
                new Dictionary<string, object?>
                {
                    ["instance"] = instance.Name,
                    ["missing"] = missing,
                    ["published"] = manifest.PortMappings
                        .Select(x => x.ContainerPort)
                        .Distinct()
                        .OrderBy(x => x)
                        .ToList(),
                });
        }
    }

    private void EnsureOnline(GatewayAgent agent)
    {
        var offlineAfter = clock.UtcNow.AddSeconds(-agentOptions.Value.OfflineAfterSeconds);

        if (agent.LastSeenAt is null || agent.LastSeenAt < offlineAfter)
        {
            throw BusinessErrorException.ConflictWithDetails(
                "stream_profile_agent_offline",
                $"代理离线：{agent.Name}。",
                new Dictionary<string, object?>
                {
                    ["agent"] = agent.Name,
                    ["reasonCode"] = GatewayRuntimeReasonCodes.AgentOffline,
                    ["remediation"] = "确认网关代理进程正在运行且证书有效，等待下一次心跳。",
                });
        }
    }

    private IReadOnlyList<StreamTarget> LegacyTargets(IReadOnlyList<GatewayAgent> agents)
    {
        var targets = new List<StreamTarget>();

        foreach (var agent in agents)
        {
            EnsureOnline(agent);

            var manifest = GatewayRuntimeManifestReader.Parse(agent.Capabilities);
            var runtime = manifest.AvailableRuntime();

            if (runtime is not null
                && (!runtime.Running
                    || !runtime.HasOperation(GatewayRuntimeOperations.ListenersApply)))
            {
                continue;
            }

            targets.Add(new StreamTarget(null, agent));
        }

        if (targets.Count == 0)
        {
            throw BusinessErrorException.Conflict("stream_profile_agent_offline", "没有可用代理。");
        }

        return targets;
    }

    private async Task<(List<GatewayInstance> Instances, List<GatewayAgent> Agents)> LoadAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var instances = await db.GatewayInstances
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId && x.DeletedAt == null)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        var agents = await db.GatewayAgents
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId && x.Status == GatewayAgentStatuses.Active)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        return (instances, agents);
    }
}
