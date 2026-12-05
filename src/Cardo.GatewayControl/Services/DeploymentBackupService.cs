using System.Text;
using System.Text.Json.Nodes;
using Cardo.Certificates.Abstractions;
using Cardo.Data;
using Cardo.GatewayControl.Compilation;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 面板侧部署备份：导出业务模型、原生资源与密钥密文（不含明文），用于恢复到新部署。
/// 与声明式 APISIX 导出（Phase 6）职责不同：本备份只在 Cardo 面板之间恢复。
/// </summary>
public sealed class DeploymentBackupService(
    CardoDbContext db,
    ICertificateQuery certificates,
    IClock clock)
{
    public const string Format = "cardo.deployment-backup";
    public const int FormatVersion = 1;
    public const long MaxBytes = 16 * 1024 * 1024;

    public async Task<JsonObject> ExportAsync(Guid deploymentId, CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
                             .Include(x => x.Environment)
                             .AsNoTracking()
                             .FirstOrDefaultAsync(x => x.Id == deploymentId && x.DeletedAt == null, cancellationToken)
                         ?? throw BusinessErrorException.NotFound("网关部署");

        var applications = await db.GatewayApplications.AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId).ToListAsync(cancellationToken);
        var routes = await db.GatewayRoutes.AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId).ToListAsync(cancellationToken);
        var bindings = await db.GatewayRouteConsumerBindings.AsNoTracking()
            .Where(x => db.GatewayRoutes.Any(r => r.Id == x.RouteId && r.DeploymentId == deploymentId))
            .ToListAsync(cancellationToken);
        var clusters = await db.GatewayUpstreamClusters.AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId).ToListAsync(cancellationToken);
        var destinations = await db.GatewayDestinations.AsNoTracking()
            .Where(x => db.GatewayUpstreamClusters.Any(c => c.Id == x.ClusterId && c.DeploymentId == deploymentId))
            .ToListAsync(cancellationToken);
        var certificateBindings = await db.GatewayCertificateBindings.AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId).ToListAsync(cancellationToken);
        var certificateDescriptors = await certificates.FindManyAsync(
            certificateBindings.Select(x => x.CertificateId).Distinct().ToList(),
            cancellationToken);
        var consumers = await db.GatewayConsumers.AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId).ToListAsync(cancellationToken);
        var groups = await db.GatewayConsumerGroups.AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId).ToListAsync(cancellationToken);
        var credentials = await db.GatewayConsumerCredentials.AsNoTracking()
            .Include(x => x.Secrets)
            .Where(x => db.GatewayConsumers.Any(c => c.Id == x.ConsumerId && c.DeploymentId == deploymentId))
            .ToListAsync(cancellationToken);
        var globalPlugins = await db.GatewayGlobalPlugins.AsNoTracking()
            .FirstOrDefaultAsync(x => x.DeploymentId == deploymentId, cancellationToken);
        var metadata = await db.GatewayPluginMetadata.AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId).ToListAsync(cancellationToken);
        var nativeResources = await db.GatewayNativeResources.AsNoTracking()
            .Include(x => x.Secrets)
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);
        var patches = await db.GatewayResourcePatches.AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId).ToListAsync(cancellationToken);

        var snapshotVersion = deployment.AppliedReleaseId is { } releaseId
            ? await db.GatewayReleases.AsNoTracking()
                .Where(x => x.Id == releaseId)
                .Select(x => x.Version)
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        var now = clock.UtcNow;

        var document = new JsonObject
        {
            ["format"] = Format,
            ["formatVersion"] = FormatVersion,
            ["exportedAt"] = now,
            ["source"] = new JsonObject
            {
                ["deploymentId"] = deployment.Id.ToString(),
                ["name"] = deployment.Name,
                ["environment"] = deployment.Environment?.Name,
                ["apisixVersion"] = deployment.ApisixVersion,
                ["appliedReleaseId"] = deployment.AppliedReleaseId?.ToString(),
                ["snapshotVersion"] = snapshotVersion,
            },
            ["settings"] = new JsonObject
            {
                ["identityMode"] = deployment.IdentityMode,
                ["unsafePluginsEnabled"] = deployment.UnsafePluginsEnabled,
                ["nativeResourcesEnabled"] = deployment.NativeResourcesEnabled,
                ["pluginInstallationsEnabled"] = deployment.PluginInstallationsEnabled,
            },
            ["model"] = new JsonObject
            {
                ["applications"] = Array(applications, x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["name"] = x.Name,
                    ["description"] = x.Description,
                    ["resourceIdentifier"] = x.ResourceIdentifier,
                    ["enabled"] = x.Enabled,
                }),
                ["routes"] = Array(routes, x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["applicationId"] = x.ApplicationId.ToString(),
                    ["kind"] = x.Kind,
                    ["name"] = x.Name,
                    ["description"] = x.Description,
                    ["hosts"] = StringArray(x.Hosts),
                    ["paths"] = Json(x.Paths),
                    ["vars"] = Json(x.Vars),
                    ["remoteAddrs"] = StringArray(x.RemoteAddrs),
                    ["methods"] = StringArray(x.Methods),
                    ["methodScopes"] = Json(x.MethodScopes),
                    ["priority"] = x.Priority,
                    ["enableWebsocket"] = x.EnableWebsocket,
                    ["protection"] = x.Protection,
                    ["upstreamClusterId"] = x.UpstreamClusterId?.ToString(),
                    ["trafficSplit"] = Json(x.TrafficSplit),
                    ["serverAddr"] = x.ServerAddr,
                    ["serverPort"] = x.ServerPort,
                    ["remoteAddr"] = x.RemoteAddr,
                    ["sni"] = x.Sni,
                    ["snis"] = StringArray(x.Snis),
                    ["tlsPassthrough"] = x.TlsPassthrough,
                    ["plugins"] = Json(x.Plugins),
                    ["enabled"] = x.Enabled,
                }),
                ["routeBindings"] = Array(bindings, x => new JsonObject
                {
                    ["routeId"] = x.RouteId.ToString(),
                    ["consumerId"] = x.ConsumerId?.ToString(),
                    ["consumerGroupId"] = x.ConsumerGroupId?.ToString(),
                }),
                ["clusters"] = Array(clusters, x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["name"] = x.Name,
                    ["description"] = x.Description,
                    ["scheme"] = x.Scheme,
                    ["lbType"] = x.LbType,
                    ["hashOn"] = x.HashOn,
                    ["hashKey"] = x.HashKey,
                    ["passHost"] = x.PassHost,
                    ["upstreamHost"] = x.UpstreamHost,
                    ["retries"] = x.Retries,
                    ["healthCheckEnabled"] = x.HealthCheckEnabled,
                    ["healthCheckType"] = x.HealthCheckType,
                    ["healthCheckPath"] = x.HealthCheckPath,
                    ["healthCheckInterval"] = x.HealthCheckInterval,
                    ["healthCheckTimeout"] = x.HealthCheckTimeout,
                    ["healthCheckHealthy"] = x.HealthCheckHealthy,
                    ["healthCheckUnhealthy"] = x.HealthCheckUnhealthy,
                    ["passiveHealthCheckEnabled"] = x.PassiveHealthCheckEnabled,
                    ["passiveHealthyHttpStatuses"] = IntArray(x.PassiveHealthyHttpStatuses),
                    ["passiveUnhealthyHttpStatuses"] = IntArray(x.PassiveUnhealthyHttpStatuses),
                    ["passiveHealthySuccesses"] = x.PassiveHealthySuccesses,
                    ["passiveUnhealthyHttpFailures"] = x.PassiveUnhealthyHttpFailures,
                    ["passiveUnhealthyTcpFailures"] = x.PassiveUnhealthyTcpFailures,
                    ["passiveUnhealthyTimeouts"] = x.PassiveUnhealthyTimeouts,
                    ["keepalivePoolSize"] = x.KeepalivePoolSize,
                    ["keepalivePoolRequests"] = x.KeepalivePoolRequests,
                    ["warmUpEnabled"] = x.WarmUpEnabled,
                    ["warmUpSeconds"] = x.WarmUpSeconds,
                    ["warmUpMinWeightPercent"] = x.WarmUpMinWeightPercent,
                    ["tlsVerify"] = x.TlsVerify,
                    ["tlsClientCertBindingId"] = x.TlsClientCertBindingId?.ToString(),
                    ["tlsCaCerts"] = x.TlsCaCerts,
                }),
                ["destinations"] = Array(destinations, x => new JsonObject
                {
                    ["clusterId"] = x.ClusterId.ToString(),
                    ["host"] = x.Host,
                    ["port"] = x.Port,
                    ["weight"] = x.Weight,
                    ["enabled"] = x.Enabled,
                }),
                ["certificates"] = Array(certificateBindings, x =>
                {
                    var certificate = certificateDescriptors.GetValueOrDefault(x.CertificateId);

                    return new JsonObject
                    {
                        ["id"] = x.Id.ToString(),
                        ["certificateId"] = x.CertificateId.ToString(),
                        ["certificateName"] = certificate?.Name,
                        ["source"] = certificate?.Source,
                        ["status"] = certificate?.Status,
                        ["expiresAt"] = certificate?.ExpiresAt,
                        ["materialVersion"] = x.MaterialVersion,
                        ["name"] = x.Name,
                        ["usage"] = x.Usage,
                        ["snis"] = StringArray(x.Snis),
                        ["sslProtocols"] = StringArray(x.SslProtocols),
                        ["clientCa"] = x.ClientCa,
                        ["clientDepth"] = x.ClientDepth,
                    };
                }),
                ["consumers"] = Array(consumers, x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["username"] = x.Username,
                    ["displayName"] = x.DisplayName,
                    ["enabled"] = x.Enabled,
                    ["consumerGroupId"] = x.ConsumerGroupId?.ToString(),
                }),
                ["consumerGroups"] = Array(groups, x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["name"] = x.Name,
                    ["description"] = x.Description,
                    ["plugins"] = Json(x.Plugins),
                    ["enabled"] = x.Enabled,
                }),
                ["credentials"] = Array(
                    credentials.Where(x => x.RevokedAt is null),
                    x => new JsonObject
                    {
                        ["consumerId"] = x.ConsumerId.ToString(),
                        ["type"] = x.Type,
                        ["name"] = x.Name,
                        ["identifier"] = x.Identifier,
                        ["secretPrefix"] = x.SecretPrefix,
                        ["identityHash"] = x.IdentityHash,
                        ["config"] = Json(x.Config),
                        ["secrets"] = Array(x.Secrets, s => new JsonObject
                        {
                            ["fieldPath"] = s.FieldPath,
                            ["ciphertext"] = s.Ciphertext,
                        }),
                        ["expiresAt"] = x.ExpiresAt,
                        ["createdAt"] = x.CreatedAt,
                    }),
                ["globalPlugins"] = globalPlugins is null ? null : Json(globalPlugins.Plugins),
                ["pluginMetadata"] = Array(metadata, x => new JsonObject
                {
                    ["pluginName"] = x.PluginName,
                    ["body"] = Json(x.Body),
                    ["hash"] = x.Hash,
                }),
                ["nativeResources"] = Array(nativeResources, x => new JsonObject
                {
                    ["id"] = x.Id.ToString(),
                    ["kind"] = x.Kind,
                    ["resourceId"] = x.ResourceId,
                    ["body"] = Json(x.Body),
                    ["hash"] = x.Hash,
                    ["dependencies"] = Json(x.Dependencies),
                    ["enabled"] = x.Enabled,
                    ["source"] = x.Source,
                    ["secrets"] = Array(x.Secrets, s => new JsonObject
                    {
                        ["fieldPath"] = s.FieldPath,
                        ["ciphertext"] = s.Ciphertext,
                    }),
                }),
                ["resourcePatches"] = Array(patches, x => new JsonObject
                {
                    ["kind"] = x.Kind,
                    ["resourceId"] = x.ResourceId,
                    ["patch"] = Json(x.Patch),
                }),
            },
        };

        document["checksum"] = ComputeChecksum(document);

        if (Encoding.UTF8.GetByteCount(document.ToJsonString()) > MaxBytes)
        {
            throw BusinessErrorException.Conflict(
                "backup_too_large",
                "备份超过 16 MB；请拆分部署后再导出。");
        }

        return document;
    }

    public static string ComputeChecksum(JsonObject document)
    {
        var clone = (JsonObject)document.DeepClone();
        clone.Remove("checksum");
        return "sha256:" + ResourceNormalizer.HashText(ResourceNormalizer.Serialize(clone));
    }

    private static JsonArray Array<T>(IEnumerable<T> source, Func<T, JsonObject> map)
        => new(source.Select(x => (JsonNode)map(x)).ToArray());

    private static JsonArray StringArray(IEnumerable<string> values)
        => new(values.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());

    private static JsonArray IntArray(IEnumerable<int> values)
        => new(values.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());

    /// <summary>把数据库里的 JSON 字符串嵌入为 JSON 值；损坏时退化为字符串，避免导出失败。</summary>
    private static JsonNode? Json(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(raw);
        }
        catch (System.Text.Json.JsonException)
        {
            return JsonValue.Create(raw);
        }
    }
}
