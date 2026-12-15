using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

/// <summary>插件安装的扇出目标：代理 1:1 绑定实例；旧部署允许没有实例。</summary>
public sealed record PluginTarget(GatewayInstance? Instance, GatewayAgent Agent);

public sealed record SkippedPluginTarget(Guid? InstanceId, string Name, string ReasonCode);

public sealed record PluginTargetPlan(
    IReadOnlyList<PluginTarget> Targets,
    IReadOnlyList<SkippedPluginTarget> Skipped);

/// <summary>
/// 规划插件安装的目标实例，并把目标集合冻结到安装记录。
/// 停用实例与未入网实例记为 skipped；目标离线/只读/缺能力在预检阶段失败。
/// </summary>
public sealed class PluginInstallationTargetPlanner(
    CardoDbContext db,
    IOptions<GatewayAgentOptions> agentOptions,
    IClock clock)
{
    public async Task<PluginTargetPlan> PlanAsync(
        Guid deploymentId,
        IReadOnlyList<Guid>? agentIds,
        string operation,
        CancellationToken cancellationToken)
    {
        var offlineAfter = clock.UtcNow.AddSeconds(-agentOptions.Value.OfflineAfterSeconds);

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

        if (agentIds is { Count: > 0 })
        {
            agents = agents.Where(x => agentIds.Contains(x.Id)).ToList();
        }

        var targets = new List<PluginTarget>();
        var skipped = new List<SkippedPluginTarget>();

        if (instances.Count == 0)
        {
            // 迁移前的旧部署没有实例：按代理执行，保持一个发布周期的兼容。
            foreach (var agent in agents)
            {
                EnsureTargetAvailable(agent, null, operation, offlineAfter);
                targets.Add(new PluginTarget(null, agent));
            }

            if (targets.Count == 0)
            {
                throw BusinessErrorException.Conflict(
                    "agent_not_enrolled",
                    "部署没有可用代理；请先为实例生成入网命令并完成代理入网。");
            }

            return new PluginTargetPlan(targets, skipped);
        }

        foreach (var instance in instances)
        {
            if (!instance.Enabled)
            {
                skipped.Add(new SkippedPluginTarget(instance.Id, instance.Name, "disabled"));
                continue;
            }

            var agent = agents.FirstOrDefault(x => x.InstanceId == instance.Id);

            if (agent is null)
            {
                skipped.Add(new SkippedPluginTarget(
                    instance.Id,
                    instance.Name,
                    GatewayRuntimeReasonCodes.AgentNotEnrolled));
                continue;
            }

            if (agentIds is { Count: > 0 } && !agentIds.Contains(agent.Id))
            {
                skipped.Add(new SkippedPluginTarget(instance.Id, instance.Name, "not_targeted"));
                continue;
            }

            EnsureTargetAvailable(agent, instance, operation, offlineAfter);
            targets.Add(new PluginTarget(instance, agent));
        }

        if (targets.Count == 0)
        {
            throw BusinessErrorException.ConflictWithDetails(
                "agent_not_enrolled",
                "没有可执行该操作的实例；请先为启用实例完成代理入网。",
                new Dictionary<string, object?>
                {
                    ["instances"] = skipped
                        .Select(x => new { id = x.InstanceId, name = x.Name, reasonCode = x.ReasonCode })
                        .ToList(),
                });
        }

        return new PluginTargetPlan(targets, skipped);
    }

    /// <summary>把目标集合冻结到安装记录，并为每个实例生成一条带 instanceId 的命令。</summary>
    public async Task CreateCommandsAsync(
        GatewayPluginInstallation installation,
        PluginTargetPlan plan,
        string kind,
        JsonObject payload,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        installation.TargetInstanceIds = JsonSerializer.Serialize(
            plan.Targets
                .Where(x => x.Instance is not null)
                .Select(x => x.Instance!.Id)
                .ToList());

        installation.SkippedTargets = JsonSerializer.Serialize(
            plan.Skipped
                .Select(x => new
                {
                    instanceId = x.InstanceId,
                    name = x.Name,
                    reasonCode = x.ReasonCode,
                })
                .ToList());

        foreach (var target in plan.Targets)
        {
            var commandPayload = payload.DeepClone().AsObject();

            if (target.Instance is not null)
            {
                commandPayload["instanceId"] = target.Instance.Id.ToString();
            }

            db.GatewayAgentCommands.Add(new GatewayAgentCommand
            {
                Id = Guid.CreateVersion7(),
                AgentId = target.Agent.Id,
                InstanceId = target.Instance?.Id,
                DeploymentId = installation.DeploymentId,
                InstallationId = installation.Id,
                Kind = kind,
                Payload = commandPayload.ToJsonString(),
                Status = AgentCommandStatuses.Queued,
                CreatedAt = now,
            });
        }

        await Task.CompletedTask;
    }

    private static void EnsureTargetAvailable(
        GatewayAgent agent,
        GatewayInstance? instance,
        string operation,
        DateTimeOffset offlineAfter)
    {
        if (agent.LastSeenAt is null || agent.LastSeenAt < offlineAfter)
        {
            throw BusinessErrorException.ConflictWithDetails(
                "plugin_installation_agent_offline",
                $"代理离线：{agent.Name}。",
                new Dictionary<string, object?>
                {
                    ["agent"] = agent.Name,
                    ["instance"] = instance?.Name,
                    ["reasonCode"] = GatewayRuntimeReasonCodes.AgentOffline,
                    ["remediation"] = "确认网关代理进程正在运行且证书有效，等待下一次心跳。",
                });
        }

        var manifest = GatewayRuntimeManifestReader.Parse(agent.Capabilities);
        var runtime = manifest.AvailableRuntime()
                      ?? throw BusinessErrorException.ConflictWithDetails(
                          "agent_capability_unsupported",
                          $"代理 {agent.Name} 未上报可用运行时。",
                          new Dictionary<string, object?>
                          {
                              ["agent"] = agent.Name,
                              ["instance"] = instance?.Name,
                              ["reasonCode"] = manifest.Runtimes
                                  .Select(x => x.ReasonCode)
                                  .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))
                                  ?? GatewayRuntimeReasonCodes.RuntimeMissing,
                              ["remediation"] = "确认实例节点上的 APISIX 容器/运行时存在且可管理，并检查代理上报的能力清单。",
                          });

        if (!runtime.Running)
        {
            throw BusinessErrorException.ConflictWithDetails(
                "container_not_running",
                $"代理 {agent.Name} 的 APISIX 容器未运行。",
                new Dictionary<string, object?>
                {
                    ["agent"] = agent.Name,
                    ["instance"] = instance?.Name,
                    ["reasonCode"] = GatewayRuntimeReasonCodes.ContainerNotRunning,
                    ["remediation"] = "启动 APISIX 容器/服务后等待代理下一次心跳。",
                });
        }

        var requiresWrite = operation is GatewayRuntimeOperations.PluginInstall
            or GatewayRuntimeOperations.PluginRemove;

        if (requiresWrite && !runtime.PluginsWritable)
        {
            throw BusinessErrorException.ConflictWithDetails(
                GatewayRuntimeReasonCodes.PluginsReadOnly,
                $"实例 {instance?.Name ?? agent.Name} 的插件目录只读，无法安装或卸载插件。",
                new Dictionary<string, object?>
                {
                    ["agent"] = agent.Name,
                    ["instance"] = instance?.Name,
                    ["path"] = runtime.PluginsPath,
                    ["reasonCode"] = GatewayRuntimeReasonCodes.PluginsReadOnly,
                    ["remediation"] = "为实例挂载可写插件目录，或使用可管理的网关实例。",
                });
        }

        if (!runtime.HasOperation(operation))
        {
            throw BusinessErrorException.ConflictWithDetails(
                GatewayRuntimeReasonCodes.OperationUnsupported,
                $"实例 {instance?.Name ?? agent.Name} 的运行时未声明 {operation} 操作。",
                new Dictionary<string, object?>
                {
                    ["agent"] = agent.Name,
                    ["instance"] = instance?.Name,
                    ["operation"] = operation,
                    ["operations"] = runtime.Operations,
                    ["reasonCode"] = GatewayRuntimeReasonCodes.OperationUnsupported,
                    ["remediation"] = "确认代理上报的运行时清单包含该操作；必要时升级代理。",
                });
        }
    }
}
