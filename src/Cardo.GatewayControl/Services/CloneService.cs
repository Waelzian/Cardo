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
public sealed class CloneService(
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

        if (source.EnvironmentId != target.EnvironmentId)
        {
            throw BusinessErrorException.Conflict(
                "cross_environment_clone",
                "只允许在同一个环境内克隆部署。");
        }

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
                               || await db.GatewayCertificates.AnyAsync(x => x.DeploymentId == targetId, cancellationToken)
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

    private async Task<(Dictionary<Guid, Guid> Map, int Destinations)> CopyClustersAsync(
        Guid sourceId,
        Guid targetId,
        Actor actor,
        DateTimeOffset now,
        Dictionary<Guid, Guid> certificateMap,
        CancellationToken cancellationToken)
    {
        var clusters = await db.GatewayUpstreamClusters
            .Include(x => x.Destinations)
            .Where(x => x.DeploymentId == sourceId)
            .ToListAsync(cancellationToken);

        var map = new Dictionary<Guid, Guid>();
        var destinationCount = 0;

        foreach (var cluster in clusters)
        {
            var newId = Guid.CreateVersion7();
            map[cluster.Id] = newId;

            var copy = new GatewayUpstreamCluster
            {
                Id = newId,
                DeploymentId = targetId,
                Name = cluster.Name,
                Description = cluster.Description,
                Scheme = cluster.Scheme,
                LbType = cluster.LbType,
                HashOn = cluster.HashOn,
                HashKey = cluster.HashKey,
                PassHost = cluster.PassHost,
                UpstreamHost = cluster.UpstreamHost,
                ConnectTimeout = cluster.ConnectTimeout,
                SendTimeout = cluster.SendTimeout,
                ReadTimeout = cluster.ReadTimeout,
                Retries = cluster.Retries,
                RetryTimeout = cluster.RetryTimeout,
                HealthCheckEnabled = cluster.HealthCheckEnabled,
                HealthCheckType = cluster.HealthCheckType,
                HealthCheckPath = cluster.HealthCheckPath,
                HealthCheckInterval = cluster.HealthCheckInterval,
                HealthCheckTimeout = cluster.HealthCheckTimeout,
                HealthCheckHealthy = cluster.HealthCheckHealthy,
                HealthCheckUnhealthy = cluster.HealthCheckUnhealthy,
                PassiveHealthCheckEnabled = cluster.PassiveHealthCheckEnabled,
                PassiveHealthyHttpStatuses = [.. cluster.PassiveHealthyHttpStatuses],
                PassiveUnhealthyHttpStatuses = [.. cluster.PassiveUnhealthyHttpStatuses],
                PassiveHealthySuccesses = cluster.PassiveHealthySuccesses,
                PassiveUnhealthyHttpFailures = cluster.PassiveUnhealthyHttpFailures,
                PassiveUnhealthyTcpFailures = cluster.PassiveUnhealthyTcpFailures,
                PassiveUnhealthyTimeouts = cluster.PassiveUnhealthyTimeouts,
                KeepalivePoolSize = cluster.KeepalivePoolSize,
                KeepalivePoolIdleTimeout = cluster.KeepalivePoolIdleTimeout,
                KeepalivePoolRequests = cluster.KeepalivePoolRequests,
                WarmUpEnabled = cluster.WarmUpEnabled,
                WarmUpSeconds = cluster.WarmUpSeconds,
                WarmUpMinWeightPercent = cluster.WarmUpMinWeightPercent,
                TlsVerify = cluster.TlsVerify,
                TlsClientCertId = cluster.TlsClientCertId is { } certId
                    ? certificateMap.GetValueOrDefault(certId)
                    : null,
                TlsCaCerts = cluster.TlsCaCerts,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actor.Id,
            };

            foreach (var destination in cluster.Destinations)
            {
                copy.Destinations.Add(new GatewayDestination
                {
                    Id = Guid.CreateVersion7(),
                    ClusterId = newId,
                    Host = destination.Host,
                    Port = destination.Port,
                    Weight = destination.Weight,
                    Enabled = destination.Enabled,
                    CreatedAt = now,
                    UpdatedAt = now,
                });
                destinationCount++;
            }

            db.GatewayUpstreamClusters.Add(copy);
        }

        return (map, destinationCount);
    }

    private async Task<Dictionary<Guid, Guid>> CopyApplicationsAsync(
        Guid sourceId,
        Guid targetId,
        Actor actor,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var applications = await db.GatewayApplications
            .Where(x => x.DeploymentId == sourceId)
            .ToListAsync(cancellationToken);

        var map = new Dictionary<Guid, Guid>();

        foreach (var application in applications)
        {
            var newId = Guid.CreateVersion7();
            map[application.Id] = newId;

            db.GatewayApplications.Add(new GatewayApplication
            {
                Id = newId,
                DeploymentId = targetId,
                Name = application.Name,
                Description = application.Description,
                ResourceIdentifier = application.ResourceIdentifier,
                Enabled = application.Enabled,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actor.Id,
            });
        }

        return map;
    }

    private async Task<Dictionary<Guid, Guid>> CopyCertificatesAsync(
        Guid sourceId,
        Guid targetId,
        Actor actor,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var certificates = await db.GatewayCertificates
            .Where(x => x.DeploymentId == sourceId)
            .ToListAsync(cancellationToken);

        var map = new Dictionary<Guid, Guid>();

        foreach (var certificate in certificates)
        {
            var newId = Guid.CreateVersion7();
            map[certificate.Id] = newId;

            var materials = CertificateMaterialJson.Parse(certificate.Pairs)
                .Select(material => new CertificateMaterial(
                    material.Cert,
                    protector.ProtectCertificateKey(
                        protector.UnprotectCertificateKey(material.KeyCiphertext)),
                    material.KeyFingerprint))
                .ToList();

            db.GatewayCertificates.Add(new GatewayCertificate
            {
                Id = newId,
                DeploymentId = targetId,
                Name = certificate.Name,
                Usage = certificate.Usage,
                Source = certificate.Source,
                SystemManaged = certificate.SystemManaged,
                Pairs = CertificateMaterialJson.Serialize(materials),
                Snis = [.. certificate.Snis],
                SslProtocols = [.. certificate.SslProtocols],
                ClientCa = certificate.ClientCa,
                ClientDepth = certificate.ClientDepth,
                AcmeIssuerId = certificate.AcmeIssuerId,
                AcmeDomains = [.. certificate.AcmeDomains],
                AutoRenew = false,
                Status = certificate.Status,
                NotBefore = certificate.NotBefore,
                ExpiresAt = certificate.ExpiresAt,
                LastIssuedAt = certificate.LastIssuedAt,
                LastError = certificate.LastError,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actor.Id,
            });
        }

        return map;
    }

    private async Task<(Dictionary<Guid, Guid> Groups, Dictionary<Guid, Guid> Consumers)> CopyConsumersAsync(
        Guid sourceId,
        Guid targetId,
        Actor actor,
        DateTimeOffset now,
        IReadOnlyDictionary<string, System.Text.Json.Nodes.JsonObject> schemas,
        CancellationToken cancellationToken)
    {
        var groups = await db.GatewayConsumerGroups
            .Where(x => x.DeploymentId == sourceId)
            .ToListAsync(cancellationToken);

        var groupMap = new Dictionary<Guid, Guid>();

        foreach (var group in groups)
        {
            var newId = Guid.CreateVersion7();
            groupMap[group.Id] = newId;

            db.GatewayConsumerGroups.Add(new GatewayConsumerGroup
            {
                Id = newId,
                DeploymentId = targetId,
                Name = group.Name,
                Description = group.Description,
                Plugins = group.Plugins,
                Enabled = group.Enabled,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actor.Id,
            });

            await pluginSecrets.CopyAsync(
                sourceId,
                targetId,
                "consumer_group",
                group.Id.ToString(),
                newId.ToString(),
                RouteModelJson.ParsePlugins(group.Plugins),
                schemas,
                cancellationToken);
        }

        var consumers = await db.GatewayConsumers
            .Where(x => x.DeploymentId == sourceId)
            .ToListAsync(cancellationToken);

        var consumerMap = new Dictionary<Guid, Guid>();

        foreach (var consumer in consumers)
        {
            var newId = Guid.CreateVersion7();
            consumerMap[consumer.Id] = newId;

            db.GatewayConsumers.Add(new GatewayConsumer
            {
                Id = newId,
                DeploymentId = targetId,
                Username = consumer.Username,
                DisplayName = consumer.DisplayName,
                Enabled = consumer.Enabled,
                ConsumerGroupId = consumer.ConsumerGroupId is { } groupId
                    ? groupMap.GetValueOrDefault(groupId)
                    : null,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actor.Id,
            });
        }

        return (groupMap, consumerMap);
    }

    private async Task<(int Count, Dictionary<Guid, Guid> Map)> CopyRoutesAsync(
        Guid sourceId,
        Guid targetId,
        Actor actor,
        DateTimeOffset now,
        Dictionary<Guid, Guid> clusterMap,
        Dictionary<Guid, Guid> applicationMap,
        Dictionary<Guid, Guid> certificateMap,
        Dictionary<Guid, Guid> consumerMap,
        Dictionary<Guid, Guid> groupMap,
        PluginSchemaSet schemas,
        CancellationToken cancellationToken)
    {
        var routes = await db.GatewayRoutes
            .Include(x => x.ConsumerBindings)
            .Where(x => x.DeploymentId == sourceId)
            .ToListAsync(cancellationToken);

        var routeMap = new Dictionary<Guid, Guid>();

        foreach (var route in routes)
        {
            if (!applicationMap.TryGetValue(route.ApplicationId, out var applicationId))
            {
                throw BusinessErrorException.Conflict(
                    "source_config_invalid",
                    "源部署存在失效的应用引用，请先修复后再克隆。");
            }

            var newId = Guid.CreateVersion7();
            routeMap[route.Id] = newId;
            var split = RouteModelJson.ParseTrafficSplit(route.TrafficSplit);
            var remappedSplit = new TrafficSplitSpec(split.Rules
                .Select(rule => new TrafficSplitRuleSpec(
                    rule.Conditions,
                    rule.Targets
                        .Where(target => clusterMap.ContainsKey(target.ClusterId))
                        .Select(target => new TrafficSplitTargetSpec(
                            clusterMap[target.ClusterId],
                            target.Weight))
                        .ToList()))
                .ToList());

            var copy = new GatewayRoute
            {
                Id = newId,
                DeploymentId = targetId,
                ApplicationId = applicationId,
                Kind = route.Kind,
                Name = route.Name,
                Description = route.Description,
                Hosts = [.. route.Hosts],
                Paths = route.Paths,
                Vars = route.Vars,
                RemoteAddrs = [.. route.RemoteAddrs],
                Methods = [.. route.Methods],
                MethodScopes = route.MethodScopes,
                Priority = route.Priority,
                EnableWebsocket = route.EnableWebsocket,
                Protection = route.Protection,
                UpstreamClusterId = route.UpstreamClusterId is { } clusterId
                    ? clusterMap.GetValueOrDefault(clusterId)
                    : null,
                TrafficSplit = RouteModelJson.SerializeTrafficSplit(remappedSplit),
                ServerAddr = route.ServerAddr,
                ServerPort = route.ServerPort,
                RemoteAddr = route.RemoteAddr,
                Sni = route.Sni,
                Snis = [.. route.Snis],
                TlsPassthrough = route.TlsPassthrough,
                Plugins = route.Plugins,
                Enabled = route.Enabled,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actor.Id,
            };

            foreach (var binding in route.ConsumerBindings)
            {
                if (binding.ConsumerId is { } consumerId
                    && consumerMap.TryGetValue(consumerId, out var newConsumerId))
                {
                    copy.ConsumerBindings.Add(new GatewayRouteConsumerBinding
                    {
                        Id = Guid.CreateVersion7(),
                        RouteId = newId,
                        ConsumerId = newConsumerId,
                    });
                }
                else if (binding.ConsumerGroupId is { } groupId
                         && groupMap.TryGetValue(groupId, out var newGroupId))
                {
                    copy.ConsumerBindings.Add(new GatewayRouteConsumerBinding
                    {
                        Id = Guid.CreateVersion7(),
                        RouteId = newId,
                        ConsumerGroupId = newGroupId,
                    });
                }
            }

            await pluginSecrets.CopyAsync(
                sourceId,
                targetId,
                "route",
                route.Id.ToString(),
                newId.ToString(),
                RouteModelJson.ParsePlugins(route.Plugins),
                schemas.Select(route.Kind == RouteKinds.Stream),
                cancellationToken);

            db.GatewayRoutes.Add(copy);
        }

        return (routes.Count, routeMap);
    }

    private async Task<int> CopyGlobalPluginsAsync(
        Guid sourceId,
        Guid targetId,
        Actor actor,
        DateTimeOffset now,
        IReadOnlyDictionary<string, System.Text.Json.Nodes.JsonObject> schemas,
        CancellationToken cancellationToken)
    {
        var global = await db.GatewayGlobalPlugins
            .FirstOrDefaultAsync(x => x.DeploymentId == sourceId, cancellationToken);

        if (global is null)
        {
            return 0;
        }

        db.GatewayGlobalPlugins.Add(new GatewayGlobalPlugin
        {
            DeploymentId = targetId,
            Plugins = global.Plugins,
            CreatedAt = now,
            UpdatedAt = now,
            UpdatedBy = actor.Id,
        });

        await pluginSecrets.CopyAsync(
            sourceId,
            targetId,
            "global",
            sourceId.ToString(),
            targetId.ToString(),
            RouteModelJson.ParsePlugins(global.Plugins),
            schemas,
            cancellationToken);

        return 1;
    }

    private async Task<int> CopyPluginMetadataAsync(
        Guid sourceId,
        Guid targetId,
        Actor actor,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var rows = await db.GatewayPluginMetadata
            .AsNoTracking()
            .Where(x => x.DeploymentId == sourceId)
            .OrderBy(x => x.PluginName)
            .ToListAsync(cancellationToken);

        foreach (var row in rows)
        {
            db.GatewayPluginMetadata.Add(new GatewayPluginMetadata
            {
                Id = Guid.CreateVersion7(),
                DeploymentId = targetId,
                PluginName = row.PluginName,
                Body = row.Body,
                Hash = row.Hash,
                CreatedAt = now,
                CreatedBy = actor.Id,
                UpdatedAt = now,
                UpdatedBy = actor.Id,
            });
        }

        return rows.Count;
    }

    private async Task<int> CopyNativeResourcesAsync(
        Guid sourceId,
        Guid targetId,
        Actor actor,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var resources = await db.GatewayNativeResources
            .Include(x => x.Secrets)
            .Where(x => x.DeploymentId == sourceId)
            .OrderBy(x => x.Kind)
            .ThenBy(x => x.ResourceId)
            .ToListAsync(cancellationToken);

        foreach (var resource in resources)
        {
            var newId = Guid.CreateVersion7();

            var copy = new GatewayNativeResource
            {
                Id = newId,
                DeploymentId = targetId,
                Kind = resource.Kind,
                ResourceId = resource.ResourceId,
                Body = resource.Body,
                Hash = resource.Hash,
                Dependencies = resource.Dependencies,
                Enabled = resource.Enabled,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actor.Id,
            };

            foreach (var secret in resource.Secrets)
            {
                copy.Secrets.Add(new GatewayNativeResourceSecret
                {
                    Id = Guid.CreateVersion7(),
                    NativeResourceId = newId,
                    FieldPath = secret.FieldPath,
                    Ciphertext = protector.ProtectPluginSecret(
                        protector.UnprotectPluginSecret(secret.Ciphertext)),
                    UpdatedAt = now,
                });
            }

            db.GatewayNativeResources.Add(copy);
        }

        return resources.Count;
    }

    private async Task<int> CopyResourcePatchesAsync(
        Guid sourceId,
        Guid targetId,
        Actor actor,
        DateTimeOffset now,
        IReadOnlyDictionary<string, string> idMap,
        CancellationToken cancellationToken)
    {
        var patches = await db.GatewayResourcePatches
            .Where(x => x.DeploymentId == sourceId)
            .ToListAsync(cancellationToken);

        foreach (var patch in patches)
        {
            var resourceId = idMap.GetValueOrDefault($"{patch.Kind}:{patch.ResourceId}") ?? patch.ResourceId;

            db.GatewayResourcePatches.Add(new GatewayResourcePatch
            {
                DeploymentId = targetId,
                Kind = patch.Kind,
                ResourceId = resourceId,
                Patch = patch.Patch,
                UpdatedBy = actor.Id,
                UpdatedAt = now,
            });
        }

        return patches.Count;
    }
}
