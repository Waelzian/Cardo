using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Apisix;

/// <summary>
/// 解析部署当前应使用的 Admin 端点：主实例优先，其次健康成员；没有实例时回退旧 AdminUrl。
/// 只有 Admin API 调用使用它；指标/健康按实例固定寻址。
/// </summary>
public interface IGatewayAdminEndpointSelector
{
    Task<string> ResolveAsync(GatewayDeployment deployment, CancellationToken cancellationToken);
}

public sealed class GatewayAdminEndpointSelector(CardoDbContext db) : IGatewayAdminEndpointSelector
{
    public async Task<string> ResolveAsync(
        GatewayDeployment deployment,
        CancellationToken cancellationToken)
    {
        var endpoints = await db.GatewayEndpoints
            .AsNoTracking()
            .Where(x => x.DeploymentId == deployment.Id
                        && x.Role == GatewayEndpointRoles.Admin
                        && x.Enabled
                        && x.DeletedAt == null
                        && x.Instance != null
                        && x.Instance.Enabled
                        && x.Instance.DeletedAt == null)
            .Select(x => new
            {
                x.Scheme,
                x.Host,
                x.Port,
                x.Path,
                Role = x.Instance!.Role,
                Health = x.Instance!.LastHealthStatus,
                CreatedAt = x.Instance!.CreatedAt,
            })
            .ToListAsync(cancellationToken);

        if (endpoints.Count == 0)
        {
            // 迁移前/无实例的旧部署继续用 AdminUrl 投影；有实例后以端点为准。
            return deployment.AdminUrl;
        }

        var selected = endpoints
            .OrderBy(x => HealthRank(x.Health))
            .ThenBy(x => x.Role == GatewayInstanceRoles.Primary ? 0 : 1)
            .ThenBy(x => x.CreatedAt)
            .First();

        return GatewayEndpointUrl.Build(selected.Scheme, selected.Host, selected.Port, selected.Path);
    }

    private static int HealthRank(string status) => status switch
    {
        DeploymentHealthStatuses.Healthy => 0,
        DeploymentHealthStatuses.Degraded => 1,
        DeploymentHealthStatuses.Unknown => 2,
        DeploymentHealthStatuses.Unauthorized => 3,
        _ => 4,
    };
}
