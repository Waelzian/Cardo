using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 托管 APISIX 的 sidecar 代理自动入网与生命周期清理。
/// 拉起失败时不阻塞网关登记，保留手动入网命令与一键重试入口。
/// </summary>
public sealed class GatewaySidecarEnrollmentService(
    CardoDbContext db,
    GatewayAgentService agents,
    IOptions<GatewayAgentOptions> options,
    AuditEventWriter audit,
    ILogger<GatewaySidecarEnrollmentService> logger,
    IGatewaySidecarLauncher? launcher = null)
{
    public static string BuildSidecarContainerName(Guid sourceAppDeploymentId)
        => $"cardo-app-{sourceAppDeploymentId.ToString("N")[..12]}-agent";

    public async Task TryEnsureForDeploymentAsync(
        GatewayDeployment deployment,
        CancellationToken cancellationToken)
    {
        if (launcher is null || deployment.HostNodeId is null || deployment.SourceAppDeploymentId is null)
        {
            return;
        }

        var sidecarInstances = await db.GatewayInstances
            .AsNoTracking()
            .Where(x => x.DeploymentId == deployment.Id
                        && x.DeletedAt == null
                        && x.AgentMode == GatewayAgentModes.Sidecar)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        foreach (var instance in sidecarInstances)
        {
            var bound = await db.GatewayAgents.AnyAsync(
                x => x.InstanceId == instance.Id && x.Status != GatewayAgentStatuses.Revoked,
                cancellationToken);
            if (bound)
            {
                continue;
            }

            await EnsureForInstanceAsync(
                deployment,
                instance,
                new Actor(null, "system", null),
                cancellationToken);
        }
    }

    public async Task<SidecarRetryResponse> RetryInstanceAsync(
        Guid instanceId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        if (launcher is null)
        {
            throw BusinessErrorException.Conflict("sidecar_launcher_missing", "控制面未装配 sidecar 调度器。");
        }

        var instance = await db.GatewayInstances
            .AsNoTracking()
            .Include(x => x.Deployment)
            .FirstOrDefaultAsync(x => x.Id == instanceId && x.DeletedAt == null, cancellationToken)
            ?? throw BusinessErrorException.NotFound("网关实例");

        if (instance.AgentMode != GatewayAgentModes.Sidecar)
        {
            throw BusinessErrorException.Conflict(
                "agent_mode_not_sidecar",
                "该实例的 Agent 模式不是 sidecar，不能触发自动入网。");
        }

        var deployment = instance.Deployment
            ?? throw BusinessErrorException.NotFound("网关部署");

        if (deployment.HostNodeId is null || deployment.SourceAppDeploymentId is null)
        {
            throw BusinessErrorException.Conflict(
                "sidecar_missing_host_node",
                "该实例缺少来源应用或宿主机节点信息，请使用手动入网命令。");
        }

        var bound = await db.GatewayAgents.AnyAsync(
            x => x.InstanceId == instance.Id && x.Status != GatewayAgentStatuses.Revoked,
            cancellationToken);
        if (bound)
        {
            throw BusinessErrorException.Conflict("gateway_instance_already_bound", "该实例已绑定代理，无需重复入网。");
        }

        var result = await EnsureForInstanceAsync(deployment, instance, actor, cancellationToken);
        return new SidecarRetryResponse(result.Success, result.Message);
    }

    public async Task TryRemoveForDeploymentAsync(
        GatewayDeployment deployment,
        bool removeVolume,
        CancellationToken cancellationToken)
    {
        if (launcher is null || deployment.HostNodeId is null || deployment.SourceAppDeploymentId is null)
        {
            return;
        }

        var containerName = BuildSidecarContainerName(deployment.SourceAppDeploymentId.Value);
        await launcher.RemoveSidecarAsync(
            deployment.HostNodeId.Value,
            containerName,
            removeVolume,
            cancellationToken);
    }

    private async Task<GatewaySidecarLaunchResult> EnsureForInstanceAsync(
        GatewayDeployment deployment,
        GatewayInstance instance,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var hostNodeId = deployment.HostNodeId!.Value;
        var sourceAppId = deployment.SourceAppDeploymentId!.Value;
        var containerName = BuildSidecarContainerName(sourceAppId);

        if (string.IsNullOrWhiteSpace(instance.RuntimeResourceRef))
        {
            return new GatewaySidecarLaunchResult(false, "实例缺少目标 APISIX 容器名（runtimeResourceRef）。");
        }

        var image = string.IsNullOrWhiteSpace(options.Value.SidecarImage)
            ? "cardo-agent:latest"
            : options.Value.SidecarImage.Trim();

        AgentEnrollmentTokenResponse token;
        try
        {
            token = await agents.CreateEnrollmentTokenAsync(
                deployment.Id,
                instance.Id,
                actor,
                cancellationToken);
        }
        catch (BusinessErrorException ex)
        {
            return new GatewaySidecarLaunchResult(false, ex.Message);
        }

        string? portRange = instance.StreamPortRangeStart is { } start
            ? $"{start}-{instance.StreamPortRangeEnd ?? start}"
            : null;
        var runtimeKind = string.IsNullOrWhiteSpace(instance.RuntimeProvider)
            ? GatewayRuntimeKinds.Docker
            : GatewayRuntimeManifest.NormalizeKind(instance.RuntimeProvider);

        var spec = new GatewaySidecarSpec(
            ContainerName: containerName,
            Image: image,
            PanelUrl: token.PanelUrl,
            EnrollToken: token.Token,
            AgentName: instance.Name,
            RuntimeKind: runtimeKind,
            TargetContainer: instance.RuntimeResourceRef,
            StreamPortRange: portRange,
            ServerCertSha256: token.ServerCertificateSha256,
            InstanceId: instance.Id);

        var result = await launcher!.EnsureSidecarAsync(hostNodeId, spec, cancellationToken);

        await audit.WriteAsync(
            "gateway.sidecar.auto_enroll_dispatched",
            actor.Id,
            actor.Name,
            "gateway_instance",
            instance.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                deploymentId = deployment.Id,
                hostNodeId,
                containerName,
                image,
                success = result.Success,
                message = result.Message,
            }),
            actor.IpAddress,
            cancellationToken,
            actorType: actor.Id is null ? "system" : "user",
            result: result.Success ? "success" : "failed");

        if (!result.Success)
        {
            logger.LogWarning(
                "网关实例 {InstanceId} 自动拉起 sidecar 失败：{Message}",
                instance.Id,
                result.Message);
        }

        return result;
    }
}
