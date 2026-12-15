using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class GatewayAgentService
{
    /// <summary>
    /// 入网预检：代理必须上报至少一个可用运行时；未上报运行时的旧代理保持兼容。
    /// </summary>
    private static GatewayRuntimeManifest EnsureRuntimeAvailable(AgentEnrollmentRequest request)
    {
        if (request.RuntimeManifest is not { } element)
        {
            return GatewayRuntimeManifest.Empty;
        }

        var manifest = GatewayRuntimeManifestReader.Parse(element.GetRawText());
        var requestedKind = request.RuntimeKind;

        var available = string.IsNullOrWhiteSpace(requestedKind)
            ? manifest.Runtimes.FirstOrDefault(x => x.Available)
            : manifest.Runtimes.FirstOrDefault(x =>
                x.Available
                && string.Equals(
                    GatewayRuntimeManifest.NormalizeKind(x.Kind),
                    GatewayRuntimeManifest.NormalizeKind(requestedKind),
                    StringComparison.Ordinal));

        if (available is not null)
        {
            return manifest;
        }

        var reason = manifest.Runtimes
                         .Select(x => x.ReasonCode)
                         .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))
                     ?? GatewayRuntimeReasonCodes.RuntimeMissing;

        throw BusinessErrorException.ConflictWithDetails(
            "runtime_unavailable",
            "代理未探测到可管理的 APISIX 运行时；请在节点上运行 cardo-agent doctor 排查。",
            new Dictionary<string, object?>
            {
                ["reasonCode"] = reason,
                ["runtimeKind"] = requestedKind,
                ["runtimes"] = manifest.Runtimes
                    .Select(x => new
                    {
                        kind = x.Kind,
                        available = x.Available,
                        reasonCode = x.ReasonCode,
                        running = x.Running,
                    })
                    .ToList(),
            });
    }

    /// <summary>
    /// 1 代理 1 实例：显式 ID 优先；否则只有唯一未绑定实例时自动绑定；
    /// 部署还没有实例时按代理名创建，多于一个未绑定实例则要求显式指定。
    /// </summary>
    private async Task<GatewayInstance> ResolveInstanceAsync(
        GatewayDeployment deployment,
        string agentName,
        Guid? requestedInstanceId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (requestedInstanceId is { } instanceId)
        {
            var instance = await db.GatewayInstances
                               .FirstOrDefaultAsync(
                                   x => x.Id == instanceId
                                        && x.DeploymentId == deployment.Id
                                        && x.DeletedAt == null,
                                   cancellationToken)
                           ?? throw BusinessErrorException.NotFound("网关实例");

            if (await db.GatewayAgents.AnyAsync(
                    x => x.InstanceId == instanceId && x.Status != GatewayAgentStatuses.Revoked,
                    cancellationToken))
            {
                throw BusinessErrorException.Conflict(
                    "gateway_instance_already_bound",
                    $"实例 {instance.Name} 已绑定其他代理。");
            }

            return instance;
        }

        var instances = await db.GatewayInstances
            .Where(x => x.DeploymentId == deployment.Id && x.DeletedAt == null)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        var boundIds = await db.GatewayAgents
            .Where(x => x.DeploymentId == deployment.Id
                        && x.InstanceId != null
                        && x.Status != GatewayAgentStatuses.Revoked)
            .Select(x => x.InstanceId!.Value)
            .ToListAsync(cancellationToken);

        var unbound = instances.Where(x => !boundIds.Contains(x.Id)).ToList();

        if (unbound.Count == 1)
        {
            return unbound[0];
        }

        if (instances.Count == 0)
        {
            return CreateInstanceForAgent(deployment, agentName, now);
        }

        throw BusinessErrorException.ConflictWithDetails(
            "gateway_instance_required",
            unbound.Count == 0
                ? "部署内所有实例都已绑定代理；请先新增实例，或在入网命令中指定 --instance。"
                : "部署有多个未绑定实例；请在入网 token 或入网命令中指定实例。",
            new Dictionary<string, object?>
            {
                ["instances"] = unbound
                    .Select(x => new { id = x.Id, name = x.Name })
                    .ToList(),
            });
    }

    private GatewayInstance CreateInstanceForAgent(
        GatewayDeployment deployment,
        string agentName,
        DateTimeOffset now)
    {
        var instance = new GatewayInstance
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deployment.Id,
            Name = agentName.Length <= 100 ? agentName : agentName[..100],
            Role = GatewayInstanceRoles.Primary,
            Enabled = true,
            AgentMode = GatewayAgentModes.External,
            HostNodeId = deployment.HostNodeId,
            ObservedPortMappings = "[]",
            RuntimeLimits = "{}",
            LastHealthStatus = DeploymentHealthStatuses.Unknown,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.GatewayInstances.Add(instance);
        return instance;
    }
}
