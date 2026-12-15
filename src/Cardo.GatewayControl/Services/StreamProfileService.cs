using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 部署级四层监听档案：期望 stream_proxy 条目、结构校验、代理应用、漂移与回滚。
/// 证书由 ssls 资源按 SNI 提供，本服务不保存证书材料。
/// </summary>
public sealed partial class StreamProfileService(
    CardoDbContext db,
    IGatewayDataPlane apisix,
    DeploymentCredentialStore credentials,
    Apisix.IGatewayAdminEndpointSelector adminEndpoints,
    StreamProfileTargetPlanner targets,
    GatewayAgentSessionHub sessions,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<StreamProfileResponse> GetAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        await LoadDeploymentAsync(deploymentId, cancellationToken);
        var profile = await db.GatewayStreamProfiles
            .FirstOrDefaultAsync(x => x.DeploymentId == deploymentId, cancellationToken);

        if (profile is { Status: StreamProfileStatuses.Applied or StreamProfileStatuses.Drift })
        {
            var agents = await db.GatewayAgents
                .Where(x => x.DeploymentId == deploymentId && x.Status == GatewayAgentStatuses.Active)
                .ToListAsync(cancellationToken);

            var compared = false;
            var drifted = false;

            foreach (var agent in agents)
            {
                if (!HasStreamProxy(agent.Capabilities))
                {
                    continue;
                }

                compared = true;
                if (!string.Equals(
                        HashListeners(ParseActualListeners(agent.Capabilities)),
                        profile.AppliedHash,
                        StringComparison.Ordinal))
                {
                    drifted = true;
                    break;
                }
            }

            if (compared && drifted && profile.Status != StreamProfileStatuses.Drift)
            {
                profile.Status = StreamProfileStatuses.Drift;
                profile.UpdatedAt = clock.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
            }
            else if (compared && !drifted && profile.Status == StreamProfileStatuses.Drift)
            {
                profile.Status = StreamProfileStatuses.Applied;
                profile.UpdatedAt = clock.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
            }
        }

        return ToResponse(deploymentId, profile);
    }

    public async Task<StreamProfileResponse> UpdateAsync(
        Guid deploymentId,
        StreamProfileUpdateRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await LoadDeploymentAsync(deploymentId, cancellationToken);
        var listeners = NormalizeListeners(request.Listeners);

        var profile = await db.GatewayStreamProfiles
            .FirstOrDefaultAsync(x => x.DeploymentId == deploymentId, cancellationToken);

        if (profile is null)
        {
            profile = new GatewayStreamProfile
            {
                DeploymentId = deploymentId,
                Listeners = listeners.ToJsonString(),
                Revision = 1,
                Status = StreamProfileStatuses.Draft,
                UpdatedBy = actor.Id,
                UpdatedAt = clock.UtcNow,
            };
            db.GatewayStreamProfiles.Add(profile);
        }
        else
        {
            RowVersion.Apply(db, profile, request.Version);
            profile.Listeners = listeners.ToJsonString();
            profile.Revision += 1;
            profile.Status = StreamProfileStatuses.Draft;
            profile.UpdatedBy = actor.Id;
            profile.UpdatedAt = clock.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.stream_profile.saved",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new { revision = profile.Revision, listeners = listeners.ToJsonString() }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(deploymentId, profile);
    }

    public async Task<StreamProfileResponse> ImportAsync(
        Guid deploymentId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await LoadDeploymentAsync(deploymentId, cancellationToken);
        var plan = await targets.PlanRollbackAsync(deploymentId, cancellationToken);

        var capabilities = plan.Targets.FirstOrDefault()?.Agent.Capabilities ?? "{}";
        var listeners = ParseActualListeners(capabilities);
        var existing = await db.GatewayStreamProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.DeploymentId == deploymentId, cancellationToken);
        var request = new StreamProfileUpdateRequest(
            listeners,
            existing is null ? null : RowVersion.Read(db, existing));

        return await UpdateAsync(deploymentId, request, actor, cancellationToken);
    }
}
