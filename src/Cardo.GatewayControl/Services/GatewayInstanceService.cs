using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 网关实例与端点的管理：实例是运行/健康/指标单位，端点是 Admin、指标与数据面的可达地址。
/// 部署级 AdminUrl 只作为主实例端点的投影维护，不再单独编辑。
/// </summary>
public sealed partial class GatewayInstanceService(
    CardoDbContext db,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<GatewayInstanceResponse> CreateAsync(
        Guid deploymentId,
        GatewayInstanceInput input,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await RequireDeploymentAsync(deploymentId, cancellationToken);
        var name = GatewayInstanceRules.RequireName(input.Name);
        var role = GatewayInstanceRules.RequireRole(input.Role, defaultRole: GatewayInstanceRoles.Member);
        var agentMode = GatewayInstanceRules.RequireAgentMode(input.AgentMode);
        var enabled = input.Enabled ?? true;
        var endpoints = GatewayEndpointSync.Normalize(input.Endpoints);

        if (enabled && !endpoints.Any(x => x.Role == GatewayEndpointRoles.Admin && (x.Enabled ?? true)))
        {
            throw BusinessErrorException.Invalid(
                "instance_admin_endpoint_required",
                "启用实例必须至少有一个 admin 端点；可先停用实例，稍后补端点再启用。");
        }

        await EnsureNameAvailableAsync(deploymentId, null, name, cancellationToken);
        await EnsureAdminEndpointsAvailableAsync(deploymentId, null, endpoints, cancellationToken);

        var hasInstances = await db.GatewayInstances
            .AnyAsync(x => x.DeploymentId == deploymentId && x.DeletedAt == null, cancellationToken);

        if (!hasInstances)
        {
            role = GatewayInstanceRoles.Primary;
        }
        else if (role == GatewayInstanceRoles.Primary)
        {
            await DemotePrimaryAsync(deploymentId, null, cancellationToken);
        }

        GatewayInstanceRules.ValidatePortRange(input.StreamPortRangeStart, input.StreamPortRangeEnd);

        var now = clock.UtcNow;
        var instance = new GatewayInstance
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            Name = name,
            Role = role,
            Enabled = enabled,
            AgentMode = agentMode,
            HostNodeId = deployment.HostNodeId,
            RuntimeProvider = GatewayInstanceRules.Trim(input.RuntimeProvider, 50),
            RuntimeResourceRef = GatewayInstanceRules.Trim(input.RuntimeResourceRef, 200),
            StreamPortRangeStart = input.StreamPortRangeStart,
            StreamPortRangeEnd = input.StreamPortRangeEnd,
            StreamPortRangeSource = input.StreamPortRangeStart is null ? null : "declared",
            ObservedPortMappings = "[]",
            RuntimeLimits = "{}",
            LastHealthStatus = enabled
                ? DeploymentHealthStatuses.Unknown
                : "disabled",
            CreatedAt = now,
            UpdatedAt = now,
        };

        GatewayEndpointSync.Add(instance, endpoints, now);
        db.GatewayInstances.Add(instance);
        await db.SaveChangesAsync(cancellationToken);
        await ProjectAdminUrlAsync(deployment, cancellationToken);

        await audit.WriteAsync(
            "gateway.instance.created",
            actor.Id,
            actor.Name,
            "gateway_instance",
            instance.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                deployment_id = deploymentId,
                name,
                role,
                endpoints = endpoints.Select(x => new { x.Role, x.Scheme, x.Host, x.Port, x.Path }),
            }),
            actor.IpAddress,
            cancellationToken);

        var created = await LoadAsync(instance.Id, cancellationToken);
        return GatewayInstanceMapper.ToResponse(created);
    }

    public async Task<GatewayInstanceResponse> UpdateAsync(
        Guid instanceId,
        GatewayInstanceInput input,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var instance = await db.GatewayInstances
                           .Include(x => x.Endpoints.Where(e => e.DeletedAt == null))
                           .FirstOrDefaultAsync(
                               x => x.Id == instanceId && x.DeletedAt == null,
                               cancellationToken)
                       ?? throw BusinessErrorException.NotFound("网关实例");

        var deployment = await RequireDeploymentAsync(instance.DeploymentId, cancellationToken);
        var enabled = input.Enabled ?? instance.Enabled;
        var role = GatewayInstanceRules.RequireRole(input.Role, defaultRole: instance.Role);
        var endpoints = input.Endpoints is null
            ? instance.Endpoints
                .Where(x => x.DeletedAt == null)
                .Select(GatewayEndpointSync.ToInput)
                .ToList()
            : GatewayEndpointSync.Normalize(input.Endpoints);

        if (enabled && !endpoints.Any(x => x.Role == GatewayEndpointRoles.Admin && (x.Enabled ?? true)))
        {
            throw BusinessErrorException.Invalid(
                "instance_admin_endpoint_required",
                "启用实例必须至少有一个 admin 端点；可先停用实例，稍后补端点再启用。");
        }

        if (instance.Enabled && !enabled)
        {
            await EnsureNotLastEnabledAsync(instance, cancellationToken);
        }

        if (role == GatewayInstanceRoles.Primary
            && instance.Role != GatewayInstanceRoles.Primary)
        {
            await DemotePrimaryAsync(instance.DeploymentId, instance.Id, cancellationToken);
        }

        if (instance.Role == GatewayInstanceRoles.Primary
            && role != GatewayInstanceRoles.Primary)
        {
            await EnsureAnotherEnabledInstanceAsync(instance, cancellationToken);
        }

        GatewayInstanceRules.ValidatePortRange(input.StreamPortRangeStart, input.StreamPortRangeEnd);
        await EnsureAdminEndpointsAvailableAsync(
            instance.DeploymentId,
            instance.Id,
            endpoints,
            cancellationToken);

        var now = clock.UtcNow;
        instance.Name = GatewayInstanceRules.RequireName(input.Name);
        await EnsureNameAvailableAsync(
            instance.DeploymentId,
            instance.Id,
            instance.Name,
            cancellationToken);
        instance.Role = role;
        instance.Enabled = enabled;
        instance.AgentMode = GatewayInstanceRules.RequireAgentMode(input.AgentMode);
        instance.RuntimeProvider = GatewayInstanceRules.Trim(input.RuntimeProvider, 50) ?? instance.RuntimeProvider;
        instance.RuntimeResourceRef = GatewayInstanceRules.Trim(input.RuntimeResourceRef, 200) ?? instance.RuntimeResourceRef;
        instance.StreamPortRangeStart = input.StreamPortRangeStart;
        instance.StreamPortRangeEnd = input.StreamPortRangeEnd;
        instance.StreamPortRangeSource = input.StreamPortRangeStart is null
            && input.StreamPortRangeEnd is null
            ? null
            : "declared";
        instance.UpdatedAt = now;

        if (!enabled)
        {
            instance.LastHealthStatus = "disabled";
            instance.LastHealthError = null;
        }
        else if (instance.LastHealthStatus == "disabled")
        {
            instance.LastHealthStatus = DeploymentHealthStatuses.Unknown;
            instance.LastHealthError = null;
        }

        GatewayEndpointSync.Sync(instance, endpoints, now);
        await db.SaveChangesAsync(cancellationToken);
        await ProjectAdminUrlAsync(deployment, cancellationToken);

        await audit.WriteAsync(
            "gateway.instance.updated",
            actor.Id,
            actor.Name,
            "gateway_instance",
            instance.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                deployment_id = instance.DeploymentId,
                enabled,
                role,
                endpoints = endpoints.Select(x => new { x.Role, x.Scheme, x.Host, x.Port, x.Path }),
            }),
            actor.IpAddress,
            cancellationToken);

        var updated = await LoadAsync(instance.Id, cancellationToken);
        return GatewayInstanceMapper.ToResponse(updated);
    }

    public async Task DeleteAsync(
        Guid instanceId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var instance = await db.GatewayInstances
                           .FirstOrDefaultAsync(
                               x => x.Id == instanceId && x.DeletedAt == null,
                               cancellationToken)
                       ?? throw BusinessErrorException.NotFound("网关实例");

        if (instance.Enabled)
        {
            await EnsureNotLastEnabledAsync(instance, cancellationToken);
        }

        var deployment = await RequireDeploymentAsync(instance.DeploymentId, cancellationToken);
        var now = clock.UtcNow;
        instance.DeletedAt = now;
        instance.UpdatedAt = now;
        instance.Enabled = false;
        instance.LastHealthStatus = "disabled";

        await db.GatewayEndpoints
            .Where(x => x.InstanceId == instance.Id && x.DeletedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.DeletedAt, now)
                    .SetProperty(x => x.UpdatedAt, now),
                cancellationToken);

        await db.SaveChangesAsync(cancellationToken);

        // 删除主实例后提升最早的可启用成员，保证 AdminUrl 投影仍有来源。
        if (instance.Role == GatewayInstanceRoles.Primary)
        {
            var next = await db.GatewayInstances
                .Where(x => x.DeploymentId == instance.DeploymentId
                            && x.Id != instance.Id
                            && x.DeletedAt == null
                            && x.Enabled)
                .OrderBy(x => x.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);

            if (next is not null)
            {
                next.Role = GatewayInstanceRoles.Primary;
                next.UpdatedAt = now;
                await db.SaveChangesAsync(cancellationToken);
            }
        }

        await ProjectAdminUrlAsync(deployment, cancellationToken);

        await audit.WriteAsync(
            "gateway.instance.deleted",
            actor.Id,
            actor.Name,
            "gateway_instance",
            instance.Id.ToString(),
            JsonSerializer.Serialize(new { deployment_id = instance.DeploymentId }),
            actor.IpAddress,
            cancellationToken);
    }

}
