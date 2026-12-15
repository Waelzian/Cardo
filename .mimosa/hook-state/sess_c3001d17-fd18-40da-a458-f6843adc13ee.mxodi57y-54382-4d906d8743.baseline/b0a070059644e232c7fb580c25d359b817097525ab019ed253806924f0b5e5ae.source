using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

/// <summary>四层监听的目标实例：启用实例必须有已入网代理，并声明覆盖监听端口的端口段。</summary>
public sealed record StreamTarget(GatewayInstance? Instance, GatewayAgent Agent);

public sealed record StreamTargetPlan(
    IReadOnlyList<StreamTarget> Targets,
    IReadOnlyList<Guid> SkippedInstanceIds);

/// <summary>
/// 四层监听按实例预检：端口段、已发布端口映射与运行时操作能力。
/// 任一启用实例不满足即整体失败，避免"部分实例改了配置"。
/// </summary>
public sealed class StreamProfileTargetPlanner(
    CardoDbContext db,
    IOptions<GatewayAgentOptions> agentOptions,
    IClock clock)
{
    public async Task<StreamTargetPlan> PlanAsync(
        Guid deploymentId,
        IReadOnlyList<StreamListenerRequest> listeners,
        CancellationToken cancellationToken)
    {
        var (instances, agents) = await LoadAsync(deploymentId, cancellationToken);

        if (instances.Count == 0)
        {
            var legacy = LegacyTargets(agents);
            return new StreamTargetPlan(legacy, []);
        }
        var targets = new List<StreamTarget>();
        var skipped = new List<Guid>();

        foreach (var instance in instances)
        {
            if (!instance.Enabled)
            {
                skipped.Add(instance.Id);
                continue;
            }

            var agent = agents.FirstOrDefault(x => x.InstanceId == instance.Id)
                        ?? throw BusinessErrorException.ConflictWithDetails(
                            GatewayRuntimeReasonCodes.AgentNotEnrolled,
                            $"实例 {instance.Name} 未入网代理，无法应用四层监听。",
                            new Dictionary<string, object?>
                            {
                                ["instance"] = instance.Name,
                                ["instanceId"] = instance.Id,
                                ["reasonCode"] = GatewayRuntimeReasonCodes.AgentNotEnrolled,
                                ["remediation"] = "为实例生成入网命令并在目标节点运行网关代理。",
                            });

            EnsureOnline(agent);

            var manifest = GatewayRuntimeManifestReader.Parse(agent.Capabilities);
            var runtime = manifest.AvailableRuntime()
                          ?? throw BusinessErrorException.ConflictWithDetails(
                              GatewayRuntimeReasonCodes.OperationUnsupported,
                              $"实例 {instance.Name} 的代理未上报可用运行时。",
                              new Dictionary<string, object?>
                              {
                                  ["instance"] = instance.Name,
                                  ["agent"] = agent.Name,
                                  ["reasonCode"] = GatewayRuntimeReasonCodes.RuntimeUnavailable,
                                  ["remediation"] = "确认实例节点上的 APISIX 容器/运行时存在且可管理。",
                              });

            if (!runtime.Running)
            {
                throw BusinessErrorException.ConflictWithDetails(
                    "container_not_running",
                    $"实例 {instance.Name} 的 APISIX 容器未运行。",
                    new Dictionary<string, object?>
                    {
                        ["instance"] = instance.Name,
                        ["reasonCode"] = GatewayRuntimeReasonCodes.ContainerNotRunning,
                        ["remediation"] = "启动 APISIX 容器/服务后等待代理下一次心跳。",
                    });
            }

            if (!runtime.ConfigWritable
                || !runtime.HasOperation(GatewayRuntimeOperations.ListenersApply))
            {
                throw BusinessErrorException.ConflictWithDetails(
                    GatewayRuntimeReasonCodes.ConfigReadOnly,
                    $"实例 {instance.Name} 的配置目录只读，无法应用四层监听。",
                    new Dictionary<string, object?>
                    {
                        ["instance"] = instance.Name,
                        ["path"] = runtime.ConfigPath,
                        ["reasonCode"] = GatewayRuntimeReasonCodes.ConfigReadOnly,
                        ["remediation"] = "为实例挂载可写配置目录，或使用可管理的网关实例。",
                    });
            }

            ValidateRange(instance, runtime, manifest, listeners);
            targets.Add(new StreamTarget(instance, agent));
        }

        return new StreamTargetPlan(targets, skipped);
    }

    public async Task<StreamTargetPlan> PlanRollbackAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var (instances, agents) = await LoadAsync(deploymentId, cancellationToken);

        if (instances.Count == 0)
        {
            return new StreamTargetPlan(
                LegacyTargets(agents),
                []);
        }

        var targets = new List<StreamTarget>();
        var skipped = new List<Guid>();

        foreach (var instance in instances)
        {
            if (!instance.Enabled)
            {
                skipped.Add(instance.Id);
                continue;
            }

            var agent = agents.FirstOrDefault(x => x.InstanceId == instance.Id)
                        ?? throw BusinessErrorException.ConflictWithDetails(
                            GatewayRuntimeReasonCodes.AgentNotEnrolled,
                            $"实例 {instance.Name} 未入网代理，无法回滚四层监听。",
                            new Dictionary<string, object?>
                            {
                                ["instance"] = instance.Name,
                                ["instanceId"] = instance.Id,
                            });

            EnsureOnline(agent);
            targets.Add(new StreamTarget(instance, agent));
        }

        return new StreamTargetPlan(targets, skipped);
    }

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
