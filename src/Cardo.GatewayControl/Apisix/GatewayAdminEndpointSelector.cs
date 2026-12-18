using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Apisix;

/// <summary>
/// 解析部署当前应使用的 Admin 端点：主实例优先，其次健康成员；在线 GatewayAgent 优先走反向 gRPC 转发，
/// 没有在线代理时回退直接 HTTP(S) 或旧 AdminUrl。
/// </summary>
public interface IGatewayAdminEndpointSelector
{
    Task<string> ResolveAsync(GatewayDeployment deployment, CancellationToken cancellationToken);
}

public sealed class GatewayAdminEndpointSelector(
    CardoDbContext db,
    GatewayAgentSessionHub sessionHub) : IGatewayAdminEndpointSelector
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
                AgentId = x.Instance!.Agent != null && x.Instance.Agent.RevokedAt == null
                    ? (Guid?)x.Instance.Agent.Id
                    : null,
            })
            .ToListAsync(cancellationToken);

        if (endpoints.Count == 0)
        {
            var fallbackAgentId = await db.GatewayInstances
                .AsNoTracking()
                .Where(x => x.DeploymentId == deployment.Id
                            && x.Enabled
                            && x.DeletedAt == null
                            && x.Agent != null
                            && x.Agent.RevokedAt == null)
                .OrderBy(x => x.Role == GatewayInstanceRoles.Primary ? 0 : 1)
                .ThenBy(x => x.CreatedAt)
                .Select(x => (Guid?)x.Agent!.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (fallbackAgentId is { } id && sessionHub.IsOnline(id))
            {
                return GatewayAgentRelayUri.Build(id);
            }

            // 迁移前/无实例的旧部署继续用 AdminUrl 投影；有实例后以端点为准。
            return deployment.AdminUrl;
        }

        var selected = endpoints
            .OrderBy(x => x.AgentId is { } id && sessionHub.IsOnline(id) ? 0 : 1)
            .ThenBy(x => HealthRank(x.Health))
            .ThenBy(x => x.Role == GatewayInstanceRoles.Primary ? 0 : 1)
            .ThenBy(x => x.CreatedAt)
            .First();

        if (selected.AgentId is { } agentId && sessionHub.IsOnline(agentId))
        {
            return GatewayAgentRelayUri.Build(agentId);
        }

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
