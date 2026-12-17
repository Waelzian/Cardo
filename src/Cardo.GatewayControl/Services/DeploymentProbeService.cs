using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 部署探测：连通性、两把 key、APISIX 版本、插件目录与 cardo-auth 装载事实。
/// 探测写健康与插件元数据，但不改发布状态。
/// </summary>
public sealed class DeploymentProbeService(
    CardoDbContext db,
    DeploymentService deployments,
    DeploymentCredentialStore credentialStore,
    IGatewayAdminEndpointSelector adminEndpoints,
    IGatewayDataPlane apisix,
    PluginCatalogService pluginCatalog,
    IClock clock)
{
    public async Task<DeploymentProbeResponse> ProbeAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(id, cancellationToken);
        var keys = await credentialStore.FindAsync(id, cancellationToken)
                   ?? throw BusinessErrorException.Conflict(
                       "credential_missing",
                       "该部署尚未配置可用的 Admin/Viewer 凭据。");

        var connection = new ApisixConnection(
            await adminEndpoints.ResolveAsync(deployment, cancellationToken),
            keys.AdminKey,
            keys.ViewerKey);
        var admin = await apisix.ProbeAsync(connection, DataPlaneKey.Admin, cancellationToken);
        var viewerOk = false;
        var pluginCount = 0;
        string? pluginError = null;
        string? catalogWarning = null;
        bool? cardoAuthPresent = null;

        var streamSupported = deployment.StreamSupported;
        string? streamError = null;
        string? catalogHash = deployment.PluginCatalogHash;
        var streamPluginCount = 0;

        if (admin.Reachable)
        {
            var viewer = await apisix.ValidateKeyAsync(connection, DataPlaneKey.Viewer, cancellationToken);
            viewerOk = viewer.Ok;

            if (viewer.Ok)
            {
                try
                {
                    var sync = await pluginCatalog.SyncAsync(
                        deployment,
                        connection,
                        cancellationToken,
                        admin.Version ?? deployment.ApisixVersion);
                    pluginCount = sync.HttpCount;
                    streamPluginCount = sync.StreamCount;
                    streamSupported = sync.StreamSupported;
                    streamError = sync.StreamError;
                    catalogHash = sync.Hash;
                    catalogWarning = sync.Warning;
                    cardoAuthPresent = sync.CardoAuthPresent;
                }
                catch (Exception ex) when (ex is ApisixException or HttpRequestException)
                {
                    pluginError = "读取插件清单失败。";
                }
            }
        }

        var status = admin.Reachable
            ? viewerOk
                ? (pluginError is null ? DeploymentHealthStatuses.Healthy : DeploymentHealthStatuses.Degraded)
                : DeploymentHealthStatuses.Unauthorized
            : admin.ErrorKind == ApisixProbeErrorKind.Unauthorized
                ? DeploymentHealthStatuses.Unauthorized
                : DeploymentHealthStatuses.Unreachable;

        var now = clock.UtcNow;
        var healthError = status == DeploymentHealthStatuses.Healthy
            ? null
            : pluginError ?? admin.Error ?? "Viewer key 校验失败。";
        var version = string.IsNullOrWhiteSpace(admin.Version)
            ? deployment.ApisixVersion
            : admin.Version;

        // 探测与健康轮询都写部署元数据；用 ExecuteUpdate 避免 xmin 并发令牌互相打断。
        await db.GatewayDeployments
            .Where(x => x.Id == deployment.Id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.LastHealthStatus, status)
                    .SetProperty(x => x.LastHealthLatencyMs, (int)Math.Min(admin.LatencyMs, int.MaxValue))
                    .SetProperty(x => x.LastHealthError, healthError)
                    .SetProperty(x => x.LastHealthAt, now)
                    .SetProperty(
                        x => x.LastHealthChangedAt,
                        x => x.LastHealthStatus == status ? (x.LastHealthChangedAt ?? now) : now)
                    .SetProperty(x => x.UpdatedAt, now)
                    .SetProperty(x => x.ApisixVersion, version),
                cancellationToken);

        return new DeploymentProbeResponse(
            status,
            admin.StatusCode,
            admin.LatencyMs,
            version,
            admin.Reachable,
            viewerOk,
            pluginCount,
            streamPluginCount,
            streamSupported,
            streamError,
            catalogHash,
            healthError,
            now,
            catalogWarning,
            cardoAuthPresent,
            deployment.CardoAuthVersion);
    }
}
