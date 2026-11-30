using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 备份恢复：校验格式/校验和/引用/冲突后，创建一个新部署并写入模型与密文。
/// 内部 ID 全部重映射；受管资源 ID 同时映射资源补丁引用；不自动发布。
/// </summary>
public sealed class DeploymentRestoreService(
    CardoDbContext db,
    DeploymentService deployments,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<RestorePreviewResponse> PreviewAsync(
        Guid environmentId,
        RestoreDeploymentRequest request,
        CancellationToken cancellationToken)
    {
        var plan = await BuildPlanAsync(environmentId, request, cancellationToken);
        return new RestorePreviewResponse(
            plan.Conflicts.Count == 0,
            plan.Counts,
            plan.Conflicts,
            plan.Warnings);
    }

    public async Task<RestoreResultResponse> RestoreAsync(
        Guid environmentId,
        RestoreDeploymentRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var plan = await BuildPlanAsync(environmentId, request, cancellationToken);

        if (plan.Conflicts.Count > 0)
        {
            throw BusinessErrorException.Conflict(
                "restore_conflict",
                string.Join("；", plan.Conflicts));
        }

        var summary = await deployments.CreateAsync(
            environmentId,
            new CreateDeploymentRequest(
                request.Name,
                request.AdminUrl,
                request.DataPlaneUrl,
                request.AdminKey,
                request.ViewerKey,
                await NextSortOrderAsync(environmentId, cancellationToken)),
            actor,
            cancellationToken);

        var deploymentId = summary.Id;
        var now = clock.UtcNow;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var ids = new RestoreIds(deploymentId, plan.SourceDeploymentId);
            WriteModel(plan.Model, ids, deploymentId, actor.Id, now);

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            var deployment = await db.GatewayDeployments.FirstOrDefaultAsync(x => x.Id == deploymentId, cancellationToken);

            if (deployment is not null)
            {
                deployment.DeletedAt = clock.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
            }

            throw;
        }

        // 设置从备份恢复；发布前不改动目标实例。
        await db.GatewayDeployments
            .Where(x => x.Id == deploymentId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.IdentityMode, plan.IdentityMode)
                    .SetProperty(x => x.UnsafePluginsEnabled, plan.UnsafePluginsEnabled)
                    .SetProperty(x => x.NativeResourcesEnabled, plan.NativeResourcesEnabled)
                    .SetProperty(x => x.PluginInstallationsEnabled, plan.PluginInstallationsEnabled)
                    .SetProperty(x => x.UpdatedAt, now),
                cancellationToken);

        await audit.WriteAsync(
            "gateway.deployment.restored",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new
            {
                source_deployment_id = plan.SourceDeploymentId,
                checksum = plan.Checksum,
                counts = plan.Counts,
            }),
            actor.IpAddress,
            cancellationToken);

        return new RestoreResultResponse(deploymentId, plan.Counts, plan.Warnings);
    }

    private async Task<RestorePlan> BuildPlanAsync(
        Guid environmentId,
        RestoreDeploymentRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Backup))
        {
            throw BusinessErrorException.Invalid("backup_invalid", "备份内容为空。");
        }

        if (Encoding.UTF8.GetByteCount(request.Backup) > DeploymentBackupService.MaxBytes)
        {
            throw BusinessErrorException.Invalid("backup_too_large", "备份超过 16 MB。");
        }

        JsonObject document;

        try
        {
            document = JsonNode.Parse(request.Backup) as JsonObject
                       ?? throw new JsonException("root");
        }
        catch (JsonException)
        {
            throw BusinessErrorException.Invalid("backup_invalid", "备份不是合法 JSON。");
        }

        var conflicts = new List<string>();
        var warnings = new List<string>();

        if (document["format"]?.GetValue<string>() != DeploymentBackupService.Format
            || document["formatVersion"]?.GetValue<int>() != DeploymentBackupService.FormatVersion)
        {
            throw BusinessErrorException.Invalid("backup_invalid", "备份格式或版本不支持。");
        }

        var checksum = document["checksum"]?.GetValue<string>();

        if (string.IsNullOrWhiteSpace(checksum)
            || !string.Equals(checksum, DeploymentBackupService.ComputeChecksum(document), StringComparison.Ordinal))
        {
            throw BusinessErrorException.Invalid("backup_invalid", "备份校验和不匹配，文件可能被修改。");
        }

        var source = document["source"] as JsonObject;
        var sourceDeploymentId = Guid.TryParse(source?["deploymentId"]?.GetValue<string>(), out var sourceId)
            ? sourceId
            : Guid.Empty;
        var model = document["model"] as JsonObject
                    ?? throw BusinessErrorException.Invalid("backup_invalid", "备份缺少 model。");
        var settings = document["settings"] as JsonObject ?? new JsonObject();

        var environment = await db.ControlEnvironments
            .FirstOrDefaultAsync(x => x.Id == environmentId && x.DeletedAt == null, cancellationToken)
            ?? throw BusinessErrorException.NotFound("环境");

        var name = GatewayValidation.RequiredText(request.Name, 100, "部署名称");
        var adminUrl = GatewayValidation.NormalizeAdminUrl(request.AdminUrl);

        if (await db.GatewayDeployments.AnyAsync(
                x => x.EnvironmentId == environment.Id && x.DeletedAt == null && x.Name == name,
                cancellationToken))
        {
            conflicts.Add($"该环境下已存在同名部署 {name}。");
        }

        if (await db.GatewayDeployments.AnyAsync(
                x => x.AdminUrl == adminUrl && x.DeletedAt == null,
                cancellationToken))
        {
            conflicts.Add($"Admin URL {adminUrl} 已被其他部署使用。");
        }

        var applications = Rows(model, "applications");
        var routes = Rows(model, "routes");
        var bindings = Rows(model, "routeBindings");
        var clusters = Rows(model, "clusters");
        var destinations = Rows(model, "destinations");
        var certificates = Rows(model, "certificates");
        var consumers = Rows(model, "consumers");
        var groups = Rows(model, "consumerGroups");
        var credentials = Rows(model, "credentials");
        var metadata = Rows(model, "pluginMetadata");
        var nativeResources = Rows(model, "nativeResources");
        var patches = Rows(model, "resourcePatches");

        var applicationIds = Ids(applications);
        var routeIds = Ids(routes);
        var clusterIds = Ids(clusters);
        var certificateIds = Ids(certificates);
        var consumerIds = Ids(consumers);
        var groupIds = Ids(groups);

        foreach (var route in routes)
        {
            var appId = Text(route, "applicationId");

            if (appId is null || !applicationIds.Contains(appId))
            {
                conflicts.Add($"路由 {Text(route, "name") ?? "?"} 引用了备份中不存在的应用。");
            }

            var clusterId = Text(route, "upstreamClusterId");

            if (clusterId is not null && !clusterIds.Contains(clusterId))
            {
                conflicts.Add($"路由 {Text(route, "name") ?? "?"} 引用了备份中不存在的上游集群。");
            }
        }

        foreach (var binding in bindings)
        {
            if (Text(binding, "routeId") is not { } routeId || !routeIds.Contains(routeId))
            {
                conflicts.Add("路由与调用方绑定引用了备份中不存在的路由。");
            }

            if (Text(binding, "consumerId") is { } consumerId && !consumerIds.Contains(consumerId))
            {
                conflicts.Add("路由与调用方绑定引用了备份中不存在的调用方。");
            }

            if (Text(binding, "consumerGroupId") is { } groupId && !groupIds.Contains(groupId))
            {
                conflicts.Add("路由与调用方绑定引用了备份中不存在的调用方组。");
            }
        }

        foreach (var destination in destinations)
        {
            if (Text(destination, "clusterId") is not { } clusterId || !clusterIds.Contains(clusterId))
            {
                conflicts.Add("目标实例引用了备份中不存在的上游集群。");
            }
        }

        foreach (var consumer in consumers)
        {
            if (Text(consumer, "consumerGroupId") is { } groupId && !groupIds.Contains(groupId))
            {
                conflicts.Add($"调用方 {Text(consumer, "username") ?? "?"} 引用了备份中不存在的调用方组。");
            }
        }

        foreach (var cluster in clusters)
        {
            if (Text(cluster, "tlsClientCertId") is { } certId && !certificateIds.Contains(certId))
            {
                conflicts.Add($"上游集群 {Text(cluster, "name") ?? "?"} 引用了备份中不存在的客户端证书。");
            }
        }

        var excludedCertificates = new HashSet<string>(StringComparer.Ordinal);

        foreach (var certificate in certificates)
        {
            if (Text(certificate, "source") == CertificateSources.Acme)
            {
                var pairs = certificate["pairs"] as JsonArray;

                if (pairs is null || pairs.Count == 0)
                {
                    excludedCertificates.Add(Text(certificate, "id") ?? string.Empty);
                    warnings.Add(
                        $"ACME 证书 {Text(certificate, "name") ?? "?"} 尚未签发材料，未恢复。");
                }
                else
                {
                    warnings.Add(
                        $"ACME 证书 {Text(certificate, "name") ?? "?"} 按手工证书恢复；请重新绑定签发配置。");
                }
            }
        }

        foreach (var patch in patches)
        {
            var kind = Text(patch, "kind") ?? string.Empty;
            var resourceId = Text(patch, "resourceId") ?? string.Empty;

            var known = kind switch
            {
                "route" => routeIds.Contains(resourceId),
                "upstream" => clusterIds.Contains(resourceId),
                "ssl" => certificateIds.Contains(resourceId) && !excludedCertificates.Contains(resourceId),
                "global_rule" => resourceId == sourceDeploymentId.ToString(),
                _ => true,
            };

            if (!known)
            {
                conflicts.Add($"资源补丁 {kind}/{resourceId} 引用了备份中不存在的资源。");
            }
        }

        var existingHashes = await db.GatewayConsumerCredentials
            .Select(x => x.IdentityHash)
            .ToListAsync(cancellationToken);
        var hashSet = existingHashes.ToHashSet(StringComparer.Ordinal);

        foreach (var credential in credentials)
        {
            var hash = Text(credential, "identityHash") ?? Text(credential, "keyHash");

            if (hash is not null && hashSet.Contains(hash))
            {
                warnings.Add("存在与其他部署重复的凭据身份哈希，恢复时将跳过该凭据。");
            }
        }

        var counts = new RestoreCounts(
            applications.Count,
            routes.Count,
            clusters.Count,
            destinations.Count,
            certificates.Count - excludedCertificates.Count,
            consumers.Count,
            groups.Count,
            credentials.Count,
            model["globalPlugins"] is null ? 0 : 1,
            metadata.Count,
            nativeResources.Count,
            patches.Count);

        return new RestorePlan(
            model,
            sourceDeploymentId,
            checksum,
            Text(settings, "identityMode") ?? GatewayIdentityModes.Cardo,
            Bool(settings, "unsafePluginsEnabled"),
            Bool(settings, "nativeResourcesEnabled", fallback: true),
            Bool(settings, "pluginInstallationsEnabled"),
            counts,
            conflicts,
            warnings,
            excludedCertificates,
            hashSet);
    }

    private void WriteModel(
        JsonObject model,
        RestoreIds ids,
        Guid deploymentId,
        Guid? actorId,
        DateTimeOffset now)
    {
        var applications = Rows(model, "applications");
        var groups = Rows(model, "consumerGroups");
        var consumers = Rows(model, "consumers");
        var certificates = Rows(model, "certificates");
        var clusters = Rows(model, "clusters");
        var destinations = Rows(model, "destinations");
        var routes = Rows(model, "routes");
        var bindings = Rows(model, "routeBindings");
        var credentials = Rows(model, "credentials");
        var metadata = Rows(model, "pluginMetadata");
        var nativeResources = Rows(model, "nativeResources");
        var patches = Rows(model, "resourcePatches");

        var applicationMap = new Dictionary<Guid, Guid>();
        var groupMap = new Dictionary<Guid, Guid>();
        var consumerMap = new Dictionary<Guid, Guid>();
        var certificateMap = new Dictionary<Guid, Guid>();
        var clusterMap = new Dictionary<Guid, Guid>();
        var routeMap = new Dictionary<Guid, Guid>();

        foreach (var row in applications)
        {
            var oldId = ParseGuid(Text(row, "id"));
            var id = Guid.CreateVersion7();
            applicationMap[oldId] = id;

            db.GatewayApplications.Add(new GatewayApplication
            {
                Id = id,
                DeploymentId = deploymentId,
                Name = Text(row, "name") ?? "application",
                Description = Text(row, "description"),
                ResourceIdentifier = Text(row, "resourceIdentifier"),
                Enabled = Bool(row, "enabled", fallback: true),
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actorId,
            });
        }

        foreach (var row in groups)
        {
            var oldId = ParseGuid(Text(row, "id"));
            var id = Guid.CreateVersion7();
            groupMap[oldId] = id;

            db.GatewayConsumerGroups.Add(new GatewayConsumerGroup
            {
                Id = id,
                DeploymentId = deploymentId,
                Name = Text(row, "name") ?? "group",
                Description = Text(row, "description"),
                Plugins = Raw(row["plugins"]) ?? "{}",
                Enabled = Bool(row, "enabled", fallback: true),
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actorId,
            });
        }

        foreach (var row in consumers)
        {
            var oldId = ParseGuid(Text(row, "id"));
            var id = Guid.CreateVersion7();
            consumerMap[oldId] = id;
            var groupId = Text(row, "consumerGroupId") is { } groupRef ? ParseGuid(groupRef) : (Guid?)null;

            db.GatewayConsumers.Add(new GatewayConsumer
            {
                Id = id,
                DeploymentId = deploymentId,
                Username = Text(row, "username") ?? "consumer",
                DisplayName = Text(row, "displayName") ?? Text(row, "username") ?? "consumer",
                Enabled = Bool(row, "enabled", fallback: true),
                ConsumerGroupId = groupId is { } g && groupMap.TryGetValue(g, out var mapped) ? mapped : null,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actorId,
            });
        }

        foreach (var row in credentials)
        {
            var consumerRef = Text(row, "consumerId");

            if (consumerRef is null
                || !consumerMap.TryGetValue(ParseGuid(consumerRef), out var consumerId))
            {
                continue;
            }

            var type = Text(row, "type") ?? "key-auth";
            var hash = Text(row, "identityHash") ?? Text(row, "keyHash");

            if (string.IsNullOrWhiteSpace(hash))
            {
                hash = $"legacy:{Guid.NewGuid():N}";
            }

            if (ids.ExistingKeyHashes.Contains(hash))
            {
                continue;
            }

            ids.ExistingKeyHashes.Add(hash);

            var secrets = new List<GatewayConsumerCredentialSecret>();

            if (row["secrets"] is JsonArray secretRows)
            {
                foreach (var secretRow in secretRows.OfType<JsonObject>())
                {
                    if (Text(secretRow, "fieldPath") is not { } fieldPath
                        || Text(secretRow, "ciphertext") is not { } ciphertext)
                    {
                        continue;
                    }

                    secrets.Add(new GatewayConsumerCredentialSecret
                    {
                        CredentialId = Guid.Empty,
                        FieldPath = fieldPath,
                        Ciphertext = ciphertext,
                        UpdatedAt = now,
                    });
                }
            }
            else if (Text(row, "keyCiphertext") is { } legacyKey)
            {
                secrets.Add(new GatewayConsumerCredentialSecret
                {
                    CredentialId = Guid.Empty,
                    FieldPath = "plugins.key-auth.key",
                    Ciphertext = legacyKey,
                    UpdatedAt = now,
                });
            }

            var credentialId = Guid.CreateVersion7();

            foreach (var secret in secrets)
            {
                secret.CredentialId = credentialId;
            }

            db.GatewayConsumerCredentials.Add(new GatewayConsumerCredential
            {
                Id = credentialId,
                ConsumerId = consumerId,
                Type = type,
                Name = Text(row, "name"),
                Identifier = Text(row, "identifier"),
                SecretPrefix = Text(row, "secretPrefix") ?? Text(row, "keyPrefix") ?? string.Empty,
                IdentityHash = hash,
                Config = Raw(row["config"]) ?? "{}",
                ExpiresAt = DateTime(row, "expiresAt"),
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actorId,
                Secrets = secrets,
            });
        }

        foreach (var row in certificates)
        {
            var oldId = ParseGuid(Text(row, "id"));
            var id = Guid.CreateVersion7();
            certificateMap[oldId] = id;
            var acme = Text(row, "source") == CertificateSources.Acme;
            var pairs = row["pairs"] as JsonArray;

            if (acme && (pairs is null || pairs.Count == 0))
            {
                continue;
            }

            db.GatewayCertificates.Add(new GatewayCertificate
            {
                Id = id,
                DeploymentId = deploymentId,
                Name = Text(row, "name") ?? "certificate",
                Usage = Text(row, "usage") ?? CertificateUsages.Server,
                Source = acme ? CertificateSources.Manual : Text(row, "source") ?? CertificateSources.Manual,
                SystemManaged = false,
                Pairs = Raw(row["pairs"]) ?? "[]",
                Snis = Strings(row, "snis"),
                SslProtocols = Strings(row, "sslProtocols"),
                ClientCa = Text(row, "clientCa"),
                ClientDepth = Int(row, "clientDepth") ?? 1,
                AcmeIssuerId = null,
                AcmeDomains = acme ? Strings(row, "acmeDomains") : [],
                AutoRenew = false,
                Status = CertificateStatuses.Issued,
                NotBefore = DateTime(row, "notBefore"),
                ExpiresAt = DateTime(row, "expiresAt"),
                LastIssuedAt = DateTime(row, "lastIssuedAt"),
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actorId,
            });
        }

        foreach (var row in clusters)
        {
            var oldId = ParseGuid(Text(row, "id"));
            var id = Guid.CreateVersion7();
            clusterMap[oldId] = id;
            var tlsClientRef = Text(row, "tlsClientCertId");

            db.GatewayUpstreamClusters.Add(new GatewayUpstreamCluster
            {
                Id = id,
                DeploymentId = deploymentId,
                Name = Text(row, "name") ?? "upstream",
                Description = Text(row, "description"),
                Scheme = Text(row, "scheme") ?? UpstreamSchemes.Http,
                LbType = Text(row, "lbType") ?? UpstreamLoadBalancers.RoundRobin,
                HashOn = Text(row, "hashOn"),
                HashKey = Text(row, "hashKey"),
                PassHost = Text(row, "passHost") ?? UpstreamPassHosts.Node,
                UpstreamHost = Text(row, "upstreamHost"),
                Retries = Int(row, "retries") ?? 1,
                HealthCheckEnabled = Bool(row, "healthCheckEnabled"),
                HealthCheckType = Text(row, "healthCheckType") ?? HealthCheckTypes.Http,
                HealthCheckPath = Text(row, "healthCheckPath") ?? "/",
                HealthCheckInterval = Int(row, "healthCheckInterval") ?? 5,
                HealthCheckTimeout = Int(row, "healthCheckTimeout") ?? 3,
                HealthCheckHealthy = Int(row, "healthCheckHealthy") ?? 2,
                HealthCheckUnhealthy = Int(row, "healthCheckUnhealthy") ?? 3,
                PassiveHealthCheckEnabled = Bool(row, "passiveHealthCheckEnabled"),
                PassiveHealthyHttpStatuses = Ints(row, "passiveHealthyHttpStatuses"),
                PassiveUnhealthyHttpStatuses = Ints(row, "passiveUnhealthyHttpStatuses"),
                PassiveHealthySuccesses = Int(row, "passiveHealthySuccesses") ?? 5,
                PassiveUnhealthyHttpFailures = Int(row, "passiveUnhealthyHttpFailures") ?? 5,
                PassiveUnhealthyTcpFailures = Int(row, "passiveUnhealthyTcpFailures") ?? 2,
                PassiveUnhealthyTimeouts = Int(row, "passiveUnhealthyTimeouts") ?? 3,
                KeepalivePoolSize = Int(row, "keepalivePoolSize") ?? 320,
                KeepalivePoolRequests = Int(row, "keepalivePoolRequests") ?? 1000,
                WarmUpEnabled = Bool(row, "warmUpEnabled"),
                WarmUpSeconds = Int(row, "warmUpSeconds") ?? 60,
                WarmUpMinWeightPercent = Int(row, "warmUpMinWeightPercent") ?? 10,
                TlsVerify = row["tlsVerify"]?.GetValue<bool>(),
                TlsClientCertId = tlsClientRef is not null
                                  && certificateMap.TryGetValue(ParseGuid(tlsClientRef), out var mappedCert)
                    ? mappedCert
                    : null,
                TlsCaCerts = Text(row, "tlsCaCerts"),
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actorId,
            });
        }

        foreach (var row in destinations)
        {
            if (Text(row, "clusterId") is not { } clusterRef
                || !clusterMap.TryGetValue(ParseGuid(clusterRef), out var clusterId))
            {
                continue;
            }

            db.GatewayDestinations.Add(new GatewayDestination
            {
                Id = Guid.CreateVersion7(),
                ClusterId = clusterId,
                Host = Text(row, "host") ?? "127.0.0.1",
                Port = Int(row, "port") ?? 80,
                Weight = Int(row, "weight") ?? 1,
                Enabled = Bool(row, "enabled", fallback: true),
                CreatedAt = now,
                UpdatedAt = now,
            });
        }

        foreach (var row in routes)
        {
            var oldId = ParseGuid(Text(row, "id"));
            var id = Guid.CreateVersion7();
            routeMap[oldId] = id;
            var appRef = Text(row, "applicationId");
            var clusterRef = Text(row, "upstreamClusterId");
            var protection = RouteProtections.Normalize(Text(row, "protection"));

            db.GatewayRoutes.Add(new GatewayRoute
            {
                Id = id,
                DeploymentId = deploymentId,
                ApplicationId = appRef is not null && applicationMap.TryGetValue(ParseGuid(appRef), out var appId)
                    ? appId
                    : applicationMap.Values.First(),
                Kind = Text(row, "kind") ?? RouteKinds.Http,
                Name = Text(row, "name") ?? "route",
                Description = Text(row, "description"),
                Hosts = Strings(row, "hosts"),
                Paths = Raw(row["paths"]) ?? "[]",
                Vars = Raw(row["vars"]) ?? "[]",
                RemoteAddrs = Strings(row, "remoteAddrs"),
                Methods = Strings(row, "methods"),
                MethodScopes = Raw(row["methodScopes"]) ?? "{}",
                Priority = Int(row, "priority") ?? 0,
                EnableWebsocket = Bool(row, "enableWebsocket"),
                Protection = string.IsNullOrWhiteSpace(protection) ? RouteProtections.Bearer : protection,
                UpstreamClusterId = clusterRef is not null
                                    && clusterMap.TryGetValue(ParseGuid(clusterRef), out var clusterId)
                    ? clusterId
                    : null,
                TrafficSplit = Raw(row["trafficSplit"]) ?? "{}",
                ServerAddr = Text(row, "serverAddr"),
                ServerPort = Int(row, "serverPort"),
                RemoteAddr = Text(row, "remoteAddr"),
                Sni = Text(row, "sni"),
                Snis = Strings(row, "snis"),
                TlsPassthrough = Bool(row, "tlsPassthrough"),
                Plugins = Raw(row["plugins"]) ?? "{}",
                Enabled = Bool(row, "enabled", fallback: true),
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actorId,
            });
        }

        foreach (var row in bindings)
        {
            if (Text(row, "routeId") is not { } routeRef
                || !routeMap.TryGetValue(ParseGuid(routeRef), out var routeId))
            {
                continue;
            }

            var consumerRef = Text(row, "consumerId");
            var groupRef = Text(row, "consumerGroupId");

            db.GatewayRouteConsumerBindings.Add(new GatewayRouteConsumerBinding
            {
                Id = Guid.CreateVersion7(),
                RouteId = routeId,
                ConsumerId = consumerRef is not null
                             && consumerMap.TryGetValue(ParseGuid(consumerRef), out var consumerId)
                    ? consumerId
                    : null,
                ConsumerGroupId = groupRef is not null
                                  && groupMap.TryGetValue(ParseGuid(groupRef), out var groupId)
                    ? groupId
                    : null,
                CreatedAt = now,
            });
        }

        var globalPlugins = model["globalPlugins"];

        if (globalPlugins is not null)
        {
            db.GatewayGlobalPlugins.Add(new GatewayGlobalPlugin
            {
                DeploymentId = deploymentId,
                Plugins = Raw(globalPlugins) ?? "{}",
                CreatedAt = now,
                UpdatedAt = now,
                UpdatedBy = actorId,
            });
        }

        foreach (var row in metadata)
        {
            db.GatewayPluginMetadata.Add(new GatewayPluginMetadata
            {
                Id = Guid.CreateVersion7(),
                DeploymentId = deploymentId,
                PluginName = Text(row, "pluginName") ?? string.Empty,
                Body = Raw(row["body"]) ?? "{}",
                Hash = Text(row, "hash") ?? string.Empty,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actorId,
                UpdatedBy = actorId,
            });
        }

        foreach (var row in nativeResources)
        {
            var id = Guid.CreateVersion7();

            db.GatewayNativeResources.Add(new GatewayNativeResource
            {
                Id = id,
                DeploymentId = deploymentId,
                Kind = Text(row, "kind") ?? string.Empty,
                ResourceId = Text(row, "resourceId") ?? string.Empty,
                Body = Raw(row["body"]) ?? "{}",
                Hash = Text(row, "hash") ?? string.Empty,
                Dependencies = Raw(row["dependencies"]) ?? "[]",
                Enabled = Bool(row, "enabled", fallback: true),
                Source = Text(row, "source") ?? NativeResourceSources.Manual,
                CreatedBy = actorId,
                CreatedAt = now,
                UpdatedAt = now,
                Secrets = (row["secrets"] as JsonArray ?? [])
                    .OfType<JsonObject>()
                    .Select(secret => new GatewayNativeResourceSecret
                    {
                        Id = Guid.CreateVersion7(),
                        NativeResourceId = id,
                        FieldPath = Text(secret, "fieldPath") ?? string.Empty,
                        Ciphertext = Text(secret, "ciphertext") ?? string.Empty,
                        UpdatedAt = now,
                    })
                    .ToList(),
            });
        }

        foreach (var row in patches)
        {
            var kind = Text(row, "kind") ?? string.Empty;
            var resourceId = Text(row, "resourceId") ?? string.Empty;
            var mappedId = kind switch
            {
                "route" => routeMap.TryGetValue(ParseGuid(resourceId), out var mapped) ? mapped.ToString() : resourceId,
                "upstream" => clusterMap.TryGetValue(ParseGuid(resourceId), out var mapped) ? mapped.ToString() : resourceId,
                "ssl" => certificateMap.TryGetValue(ParseGuid(resourceId), out var mapped) ? mapped.ToString() : resourceId,
                "global_rule" when resourceId == ids.SourceDeploymentId.ToString() => deploymentId.ToString(),
                _ => resourceId,
            };

            db.GatewayResourcePatches.Add(new GatewayResourcePatch
            {
                DeploymentId = deploymentId,
                Kind = kind,
                ResourceId = mappedId,
                Patch = Raw(row["patch"]) ?? "{}",
                UpdatedAt = now,
                UpdatedBy = actorId,
            });
        }
    }

    private async Task<int> NextSortOrderAsync(Guid environmentId, CancellationToken cancellationToken)
        => (await db.GatewayDeployments
                .Where(x => x.EnvironmentId == environmentId && x.DeletedAt == null)
                .MaxAsync(x => (int?)x.SortOrder, cancellationToken) ?? 0) + 10;

    private static List<JsonObject> Rows(JsonObject model, string key)
        => (model[key] as JsonArray ?? []).OfType<JsonObject>().ToList();

    private static HashSet<string> Ids(IEnumerable<JsonObject> rows)
        => rows.Select(x => Text(x, "id")).Where(x => x is not null).Cast<string>()
            .ToHashSet(StringComparer.Ordinal);

    private static string? Text(JsonObject obj, string key)
    {
        var node = obj[key];
        return node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    }

    private static int? Int(JsonObject obj, string key)
    {
        var node = obj[key];
        return node is JsonValue value && value.TryGetValue<int>(out var number) ? number : null;
    }

    private static bool Bool(JsonObject obj, string key, bool fallback = false)
    {
        var node = obj[key];
        return node is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : fallback;
    }

    private static DateTimeOffset? DateTime(JsonObject obj, string key)
    {
        var node = obj[key];
        return node is JsonValue value && value.TryGetValue<DateTimeOffset>(out var time) ? time : null;
    }

    private static List<string> Strings(JsonObject obj, string key)
        => (obj[key] as JsonArray ?? []).Select(x => x?.GetValue<string>()).Where(x => x is not null)
            .Cast<string>().ToList();

    private static List<int> Ints(JsonObject obj, string key)
        => (obj[key] as JsonArray ?? []).Select(x => x?.GetValue<int>()).Where(x => x is not null)
            .Cast<int>().ToList();

    private static string? Raw(JsonNode? node)
        => node is null ? null : node.ToJsonString();

    private static Guid ParseGuid(string? value)
        => Guid.TryParse(value, out var id) ? id : Guid.Empty;

    private sealed record RestorePlan(
        JsonObject Model,
        Guid SourceDeploymentId,
        string Checksum,
        string IdentityMode,
        bool UnsafePluginsEnabled,
        bool NativeResourcesEnabled,
        bool PluginInstallationsEnabled,
        RestoreCounts Counts,
        List<string> Conflicts,
        List<string> Warnings,
        HashSet<string> ExcludedCertificates,
        HashSet<string> ExistingKeyHashes);

    private sealed class RestoreIds(Guid deploymentId, Guid sourceDeploymentId)
    {
        public Guid DeploymentId { get; } = deploymentId;
        public Guid SourceDeploymentId { get; } = sourceDeploymentId;
        public HashSet<string> ExistingKeyHashes { get; } = new(StringComparer.Ordinal);
    }
}
