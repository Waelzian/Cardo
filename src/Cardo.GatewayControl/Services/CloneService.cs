using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;
using Cardo.GatewayControl.Security;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 部署克隆：把源部署的当前草稿深拷贝到同环境的空部署，为所有实体生成全新 ID
/// 并重映射引用。证书私钥与插件密钥重新加密；ACME 证书关闭自动续期；API Key 不复制。
/// </summary>
public sealed partial class CloneService(
    CardoDbContext db,
    DeploymentService deployments,
    PluginSecretService pluginSecrets,
    PluginPolicyService pluginPolicies,
    GatewaySecretProtector protector,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<CloneResponse> CloneAsync(
        Guid sourceDeploymentId,
        CloneRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        if (sourceDeploymentId == request.TargetDeploymentId)
        {
            throw BusinessErrorException.Invalid("invalid_clone_target", "源部署与目标部署不能相同。");
        }

        var source = await deployments.FindAsync(sourceDeploymentId, cancellationToken);
        var target = await deployments.FindAsync(request.TargetDeploymentId, cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            [CardoAdvisoryLocks.ForDeployment(target.Id)],
            cancellationToken);

        await EnsureTargetEmptyAsync(target.Id, cancellationToken);

        var schemas = await pluginPolicies.GetSchemaSetAsync(source.Id, cancellationToken);
        var now = clock.UtcNow;

        var certificateMap = await CopyCertificatesAsync(source.Id, target.Id, actor, now, cancellationToken);
        var (clusterMap, destinationCount) = await CopyClustersAsync(
            source.Id,
            target.Id,
            actor,
            now,
            certificateMap,
            cancellationToken);
        var applicationMap = await CopyApplicationsAsync(source.Id, target.Id, actor, now, cancellationToken);
        var (groupMap, consumerMap) = await CopyConsumersAsync(
            source.Id,
            target.Id,
            actor,
            now,
            schemas.Http,
            cancellationToken);
        var (routeCount, routeMap) = await CopyRoutesAsync(
            source.Id,
            target.Id,
            actor,
            now,
            clusterMap,
            applicationMap,
            certificateMap,
            consumerMap,
            groupMap,
            schemas,
            cancellationToken);
        var globalCount = await CopyGlobalPluginsAsync(
            source.Id,
            target.Id,
            actor,
            now,
            schemas.Http,
            cancellationToken);
        var metadataCount = await CopyPluginMetadataAsync(
            source.Id,
            target.Id,
            actor,
            now,
            cancellationToken);

        var idMap = new Dictionary<string, string>(StringComparer.Ordinal);

        AddMap(idMap, SnapshotResourceKinds.Ssl, certificateMap);
        AddMap(idMap, SnapshotResourceKinds.Upstream, clusterMap);
        AddMap(idMap, SnapshotResourceKinds.ConsumerGroup, groupMap);
        AddMap(idMap, SnapshotResourceKinds.Route, routeMap);
        AddMap(idMap, SnapshotResourceKinds.StreamRoute, routeMap);
        idMap[$"{SnapshotResourceKinds.GlobalRule}:{source.Id}"] = target.Id.ToString();

        var nativeCount = await CopyNativeResourcesAsync(
            source.Id,
            target.Id,
            actor,
            now,
            cancellationToken);
        var patchCount = await CopyResourcePatchesAsync(
            source.Id,
            target.Id,
            actor,
            now,
            idMap,
            cancellationToken);

        target.NativeResourcesEnabled = source.NativeResourcesEnabled;

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.deployment.config.cloned",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            target.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                source_deployment_id = source.Id,
                target_deployment_id = target.Id,
                routes = routeCount,
                native_resources = nativeCount,
                resource_patches = patchCount,
            }),
            actor.IpAddress,
            cancellationToken);

        return new CloneResponse(
            source.Id,
            target.Id,
            applicationMap.Count,
            routeCount,
            clusterMap.Count,
            destinationCount,
            certificateMap.Count,
            consumerMap.Count,
            groupMap.Count,
            globalCount,
            metadataCount,
            nativeCount,
            patchCount);
    }

    private static void AddMap(
        Dictionary<string, string> idMap,
        string kind,
        Dictionary<Guid, Guid> map)
    {
        foreach (var pair in map)
        {
            idMap[$"{kind}:{pair.Key}"] = pair.Value.ToString();
        }
    }

    private async Task EnsureTargetEmptyAsync(Guid targetId, CancellationToken cancellationToken)
    {
        var hasConfiguration = await db.GatewayApplications.AnyAsync(x => x.DeploymentId == targetId, cancellationToken)
                               || await db.GatewayUpstreamClusters.AnyAsync(x => x.DeploymentId == targetId, cancellationToken)
                               || await db.GatewayRoutes.AnyAsync(x => x.DeploymentId == targetId, cancellationToken)
                               || await db.GatewayCertificateBindings.AnyAsync(x => x.DeploymentId == targetId, cancellationToken)
                               || await db.GatewayConsumers.AnyAsync(x => x.DeploymentId == targetId, cancellationToken)
                               || await db.GatewayConsumerGroups.AnyAsync(x => x.DeploymentId == targetId, cancellationToken)
                               || await db.GatewayGlobalPlugins.AnyAsync(x => x.DeploymentId == targetId, cancellationToken)
                               || await db.GatewayPluginMetadata.AnyAsync(x => x.DeploymentId == targetId, cancellationToken)
                               || await db.GatewayNativeResources.AnyAsync(x => x.DeploymentId == targetId, cancellationToken)
                               || await db.GatewayResourcePatches.AnyAsync(x => x.DeploymentId == targetId, cancellationToken);

        var hasHistory = await db.ConfigSnapshots.AnyAsync(x => x.DeploymentId == targetId, cancellationToken)
                         || await db.GatewayReleases.AnyAsync(x => x.DeploymentId == targetId, cancellationToken);

        if (hasConfiguration || hasHistory)
        {
            throw BusinessErrorException.Conflict(
                "target_not_empty",
                "目标部署已有配置或发布历史，不能作为克隆目标。");
        }
    }
}
