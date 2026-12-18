using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class GatewayInstanceService
{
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

        if (await db.GatewayAgents.AnyAsync(
                x => x.InstanceId == instance.Id && x.Status != GatewayAgentStatuses.Revoked,
                cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "gateway_instance_agent_bound",
                "该实例仍绑定网关代理；请先撤销代理后再删除实例。");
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
