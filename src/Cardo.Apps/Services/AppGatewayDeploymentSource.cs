using System.Text.Json;
using Cardo.Apps.Infrastructure;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.Apps.Services;

/// <summary>
/// 向网关模块提供已应用的网关应用快照。只读取未删除且已有已应用修订的部署；
/// 包 manifest 的 metadata.gateway 决定是否属于网关应用。
/// </summary>
public sealed class AppGatewayDeploymentSource(
    CardoDbContext db,
    AppSecretProtector protector,
    AppPackageVersionVerifier verifier,
    ILogger<AppGatewayDeploymentSource> logger) : IAppGatewayDeploymentSource
{
    public async Task<IReadOnlyList<AppGatewayRuntime>> ListGatewayDeploymentsAsync(
        CancellationToken cancellationToken = default)
    {
        var deployments = await db.AppDeployments
            .AsNoTracking()
            .Where(x => x.DeletedAt == null && x.AppliedRevisionId != null)
            .ToListAsync(cancellationToken);

        if (deployments.Count == 0)
        {
            return [];
        }

        var deploymentIds = deployments.Select(x => x.Id).ToList();
        var revisionIds = deployments.Select(x => x.AppliedRevisionId!.Value).Distinct().ToList();

        var revisions = await db.AppDeploymentRevisions
            .AsNoTracking()
            .Where(x => revisionIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var versionIds = revisions.Values.Select(x => x.PackageVersionId).Distinct().ToList();
        var versions = await db.AppPackageVersions
            .AsNoTracking()
            .Where(x => versionIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var packageIds = deployments.Select(x => x.PackageId).Distinct().ToList();
        var packages = await db.AppPackages
            .AsNoTracking()
            .Where(x => packageIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var nodeIds = deployments.Select(x => x.NodeId).Distinct().ToList();
        var nodes = await db.Servers
            .AsNoTracking()
            .Where(x => nodeIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var ports = await db.AppDeploymentPorts
            .AsNoTracking()
            .Where(x => deploymentIds.Contains(x.DeploymentId))
            .ToListAsync(cancellationToken);
        var portsByDeployment = ports
            .GroupBy(x => x.DeploymentId)
            .ToDictionary(x => x.Key, x => (IReadOnlyList<AppDeploymentPort>)x.ToList());

        var result = new List<AppGatewayRuntime>(deployments.Count);

        foreach (var deployment in deployments)
        {
            var revisionId = deployment.AppliedRevisionId!.Value;

            if (!revisions.TryGetValue(revisionId, out var revision))
            {
                logger.LogWarning(
                    "应用部署 {DeploymentId} 的已应用修订 {RevisionId} 不存在，跳过网关注册。",
                    deployment.Id,
                    revisionId);
                continue;
            }

            if (!versions.TryGetValue(revision.PackageVersionId, out var version)
                || !packages.TryGetValue(deployment.PackageId, out var package)
                || !nodes.TryGetValue(deployment.NodeId, out var node))
            {
                logger.LogWarning("应用部署 {DeploymentId} 的包、版本或节点数据缺失，跳过网关注册。", deployment.Id);
                continue;
            }

            AppPackageManifest manifest;
            try
            {
                manifest = await verifier.VerifyAsync(version, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "应用部署 {DeploymentId} 的 manifest 校验失败，跳过网关注册。", deployment.Id);
                continue;
            }

            if (manifest.Metadata.Gateway is not { } gateway)
            {
                continue;
            }

            var nodeAddress = FirstNonEmpty(node.PrivateIp, node.TunnelIp, node.PublicIp, node.DisplayAddress);
            if (nodeAddress is null)
            {
                logger.LogWarning(
                    "节点 {NodeId} 没有可用地址，应用部署 {DeploymentId} 跳过网关注册。",
                    node.Id,
                    deployment.Id);
                continue;
            }

            IReadOnlyDictionary<string, string> allSecrets;
            try
            {
                allSecrets = revision.SecretsCiphertext.Length == 0
                    ? new Dictionary<string, string>()
                    : protector.Unprotect(revision.SecretsCiphertext);
            }
            catch (InvalidOperationException ex)
            {
                logger.LogWarning(ex, "应用部署 {DeploymentId} 的敏感参数无法解密，跳过网关注册。", deployment.Id);
                continue;
            }

            var secrets = new Dictionary<string, string>(StringComparer.Ordinal);
            Keep(secrets, allSecrets, gateway.AdminKeyParameter);
            Keep(secrets, allSecrets, gateway.ViewerKeyParameter);

            result.Add(new AppGatewayRuntime(
                deployment.Id,
                deployment.Name,
                package.Slug,
                version.Version,
                node.Id,
                node.Name,
                nodeAddress,
                deployment.Status,
                deployment.Health,
                new AppGatewayDefinition(
                    gateway.AdminPort,
                    gateway.DataPlanePort,
                    gateway.AdminKeyParameter,
                    gateway.ViewerKeyParameter,
                    gateway.RegionLabelParameter,
                    gateway.LongitudeParameter,
                    gateway.LatitudeParameter,
                    gateway.MetricsPort,
                    gateway.Runtime?.Kind ?? "container.docker",
                    gateway.Runtime?.ResourceName ?? "apisix",
                    gateway.Agent?.Mode ?? "none"),
                (portsByDeployment.GetValueOrDefault(deployment.Id) ?? [])
                    .Select(x => new AppGatewayPort(
                        x.ContainerName,
                        x.PortName,
                        x.ContainerPort,
                        x.HostPort,
                        x.Protocol))
                    .ToList(),
                ReadConfig(revision.ConfigJson),
                secrets,
                deployment.UpdatedAt));
        }

        return result;
    }

    private IReadOnlyDictionary<string, string> ReadConfig(string json)
    {
        try
        {
            return AppDeploymentPlanner.DeserializeMap(json);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "应用部署修订的配置无法解析，按空配置处理。");
            return new Dictionary<string, string>();
        }
    }

    private static void Keep(
        Dictionary<string, string> target,
        IReadOnlyDictionary<string, string> source,
        string? key)
    {
        if (!string.IsNullOrWhiteSpace(key) && source.TryGetValue(key, out var value))
        {
            target[key] = value;
        }
    }

    private static string? FirstNonEmpty(params string?[] values)
        => values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.Trim();
}