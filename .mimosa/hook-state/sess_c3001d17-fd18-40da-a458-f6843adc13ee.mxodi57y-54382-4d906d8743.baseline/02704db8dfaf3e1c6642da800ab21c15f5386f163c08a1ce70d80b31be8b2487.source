using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class GatewayInstanceService
{
    public async Task<GatewayInstanceListResponse> ListAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        await RequireDeploymentAsync(deploymentId, cancellationToken);

        var rows = await db.GatewayInstances
            .AsNoTracking()
            .Include(x => x.Agent)
            .Include(x => x.Endpoints.Where(e => e.DeletedAt == null))
            .Where(x => x.DeploymentId == deploymentId && x.DeletedAt == null)
            .OrderByDescending(x => x.Role == GatewayInstanceRoles.Primary)
            .ThenBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        return new GatewayInstanceListResponse(
            deploymentId,
            rows.Select(GatewayInstanceMapper.ToResponse).ToList());
    }

    public async Task<GatewayInstanceResponse> GetAsync(
        Guid instanceId,
        CancellationToken cancellationToken)
    {
        var instance = await db.GatewayInstances
                           .AsNoTracking()
                           .Include(x => x.Agent)
                           .Include(x => x.Endpoints.Where(e => e.DeletedAt == null))
                           .FirstOrDefaultAsync(
                               x => x.Id == instanceId && x.DeletedAt == null,
                               cancellationToken)
                       ?? throw BusinessErrorException.NotFound("网关实例");

        return GatewayInstanceMapper.ToResponse(instance);
    }

    private async Task<GatewayInstance> LoadAsync(Guid id, CancellationToken cancellationToken)
        => await db.GatewayInstances
               .AsNoTracking()
               .Include(x => x.Agent)
               .Include(x => x.Endpoints.Where(e => e.DeletedAt == null))
               .FirstAsync(x => x.Id == id, cancellationToken);

    private async Task<GatewayDeployment> RequireDeploymentAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
        => await db.GatewayDeployments
               .FirstOrDefaultAsync(
                   x => x.Id == deploymentId && x.DeletedAt == null,
                   cancellationToken)
           ?? throw BusinessErrorException.NotFound("网关部署");

    private async Task EnsureNameAvailableAsync(
        Guid deploymentId,
        Guid? excludeId,
        string name,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayInstances.AnyAsync(
            x => x.DeploymentId == deploymentId
                 && x.DeletedAt == null
                 && x.Id != excludeId
                 && x.Name == name,
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict(
                "gateway_instance_name_conflict",
                $"实例名 {name} 已存在。");
        }
    }

    private async Task EnsureAdminEndpointsAvailableAsync(
        Guid deploymentId,
        Guid? excludeInstanceId,
        IReadOnlyList<GatewayEndpointInput> endpoints,
        CancellationToken cancellationToken)
    {
        foreach (var endpoint in endpoints.Where(x => x.Role == GatewayEndpointRoles.Admin))
        {
            var exists = await db.GatewayEndpoints.AnyAsync(
                x => x.Role == GatewayEndpointRoles.Admin
                     && x.DeletedAt == null
                     && x.Scheme == endpoint.Scheme
                     && x.Host == endpoint.Host
                     && x.Port == endpoint.Port
                     && x.Path == endpoint.Path
                     && x.InstanceId != (excludeInstanceId ?? Guid.Empty),
                cancellationToken);

            if (exists)
            {
                throw BusinessErrorException.Conflict(
                    "gateway_admin_endpoint_conflict",
                    $"Admin 端点已被其他实例使用：{GatewayEndpointUrl.Build(endpoint.Scheme, endpoint.Host, endpoint.Port, endpoint.Path)}。");
            }
        }
    }

    private async Task DemotePrimaryAsync(
        Guid deploymentId,
        Guid? keepInstanceId,
        CancellationToken cancellationToken)
        => await db.GatewayInstances
            .Where(x => x.DeploymentId == deploymentId
                        && x.DeletedAt == null
                        && x.Id != keepInstanceId
                        && x.Role == GatewayInstanceRoles.Primary)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(x => x.Role, GatewayInstanceRoles.Member),
                cancellationToken);

    private async Task EnsureNotLastEnabledAsync(
        GatewayInstance instance,
        CancellationToken cancellationToken)
    {
        var otherEnabled = await db.GatewayInstances.AnyAsync(
            x => x.DeploymentId == instance.DeploymentId
                 && x.Id != instance.Id
                 && x.DeletedAt == null
                 && x.Enabled,
            cancellationToken);

        if (!otherEnabled)
        {
            throw BusinessErrorException.Conflict(
                "gateway_last_instance_enabled",
                "不能停用或删除部署中最后一个启用实例；请先新增实例，或整体下线部署。");
        }
    }

    private async Task EnsureAnotherEnabledInstanceAsync(
        GatewayInstance instance,
        CancellationToken cancellationToken)
    {
        var otherEnabled = await db.GatewayInstances.AnyAsync(
            x => x.DeploymentId == instance.DeploymentId
                 && x.Id != instance.Id
                 && x.DeletedAt == null
                 && x.Enabled,
            cancellationToken);

        if (!otherEnabled)
        {
            throw BusinessErrorException.Conflict(
                "gateway_primary_required",
                "部署至少需要一个启用的主实例；请先新增实例再取消主实例角色。");
        }
    }

    public async Task ProjectAdminUrlAsync(
        GatewayDeployment deployment,
        CancellationToken cancellationToken)
    {
        var endpoint = await db.GatewayEndpoints
            .AsNoTracking()
            .Where(x => x.DeploymentId == deployment.Id
                        && x.Role == GatewayEndpointRoles.Admin
                        && x.Enabled
                        && x.DeletedAt == null
                        && x.Instance != null
                        && x.Instance.Enabled
                        && x.Instance.DeletedAt == null)
            .OrderByDescending(x => x.Instance!.Role == GatewayInstanceRoles.Primary)
            .ThenBy(x => x.Instance!.CreatedAt)
            .Select(x => new { x.Scheme, x.Host, x.Port, x.Path })
            .FirstOrDefaultAsync(cancellationToken);

        if (endpoint is null)
        {
            return;
        }

        deployment.AdminUrl = GatewayEndpointUrl.Build(
            endpoint.Scheme,
            endpoint.Host,
            endpoint.Port,
            endpoint.Path);
        deployment.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }
}
