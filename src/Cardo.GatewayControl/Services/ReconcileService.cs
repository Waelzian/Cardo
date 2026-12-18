using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 人工 reconcile：按部署的目标发布快照重新 apply + 读回验证。
/// 不创建发布、不改草稿、不分配新版本；失败按已写步骤补偿。
/// </summary>
public sealed partial class ReconcileService(
    CardoDbContext db,
    DeploymentService deployments,
    DeploymentCredentialStore credentials,
    IGatewayAdminEndpointSelector adminEndpoints,
    ApisixObservedReader observedReader,
    ApisixPrecheckService precheck,
    IGatewayDataPlane apisix,
    PluginPolicyService pluginPolicies,
    ReleaseApplier applier,
    Security.SecretScrubber scrubber,
    Security.GatewaySecretProtector protector,
    ClusterLeaseStore leases,
    IServiceScopeFactory scopeFactory,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PagedResponse<ReconcileRunResponse>> ListAsync(
        Guid deploymentId,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);
        var source = db.ReconcileRuns.Where(x => x.DeploymentId == deploymentId);
        var total = await source.CountAsync(cancellationToken);
        var runs = await source
            .OrderByDescending(x => x.StartedAt)
            .Skip((query.NormalizedPage - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        return new PagedResponse<ReconcileRunResponse>(runs.Select(ToResponse).ToList(), total);
    }
}
