using System.Text.Json.Nodes;
using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Services;

/// <summary>把备份模型写入新部署，并维护旧 ID 到新 ID 的映射。</summary>
public sealed partial class DeploymentRestoreService
{
    private sealed class RestoreWriteContext(
        JsonObject model,
        HashSet<string> excludedCertificates,
        RestoreIds ids,
        Guid deploymentId,
        Guid? actorId,
        DateTimeOffset now)
    {
        public JsonObject Model { get; } = model;
        public HashSet<string> ExcludedCertificates { get; } = excludedCertificates;
        public RestoreIds Ids { get; } = ids;
        public Guid DeploymentId { get; } = deploymentId;
        public Guid? ActorId { get; } = actorId;
        public DateTimeOffset Now { get; } = now;

        public List<JsonObject> Applications { get; } = Rows(model, "applications");
        public List<JsonObject> Groups { get; } = Rows(model, "consumerGroups");
        public List<JsonObject> Consumers { get; } = Rows(model, "consumers");
        public List<JsonObject> Credentials { get; } = Rows(model, "credentials");
        public List<JsonObject> Certificates { get; } = Rows(model, "certificates");
        public List<JsonObject> Clusters { get; } = Rows(model, "clusters");
        public List<JsonObject> Destinations { get; } = Rows(model, "destinations");
        public List<JsonObject> Routes { get; } = Rows(model, "routes");
        public List<JsonObject> Bindings { get; } = Rows(model, "routeBindings");
        public List<JsonObject> Metadata { get; } = Rows(model, "pluginMetadata");
        public List<JsonObject> NativeResources { get; } = Rows(model, "nativeResources");
        public List<JsonObject> Patches { get; } = Rows(model, "resourcePatches");

        public Dictionary<Guid, Guid> ApplicationMap { get; } = new();
        public Dictionary<Guid, Guid> GroupMap { get; } = new();
        public Dictionary<Guid, Guid> ConsumerMap { get; } = new();
        public Dictionary<Guid, Guid> CertificateMap { get; } = new();
        public Dictionary<Guid, Guid> ClusterMap { get; } = new();
        public Dictionary<Guid, Guid> RouteMap { get; } = new();
    }

    private void WriteModel(
        JsonObject model,
        HashSet<string> excludedCertificates,
        RestoreIds ids,
        Guid deploymentId,
        Guid? actorId,
        DateTimeOffset now)
    {
        var context = new RestoreWriteContext(
            model,
            excludedCertificates,
            ids,
            deploymentId,
            actorId,
            now);

        WriteConsumers(context);
        WriteTopology(context);
        WriteRoutes(context);
        WritePatches(context);
    }

    private void WriteTopology(RestoreWriteContext context)
    {
        foreach (var row in context.Certificates)
        {
            var oldId = ParseGuid(Text(row, "id"));
            var certificateId = ParseGuid(Text(row, "certificateId"));

            if (certificateId == Guid.Empty)
            {
                continue;
            }

            // 平台证书不存在的绑定已在 BuildPlan 中排除并告警；绝不写入会触发外键冲突的悬空引用。
            if (context.ExcludedCertificates.Contains(Text(row, "id") ?? string.Empty))
            {
                continue;
            }

            var id = Guid.CreateVersion7();
            context.CertificateMap[oldId] = id;

            db.GatewayCertificateBindings.Add(new GatewayCertificateBinding
            {
                Id = id,
                DeploymentId = context.DeploymentId,
                CertificateId = certificateId,
                Name = Text(row, "name") ?? "certificate",
                Usage = Text(row, "usage") ?? CertificateUsages.Server,
                Snis = Strings(row, "snis"),
                SslProtocols = Strings(row, "sslProtocols"),
                ClientCa = Text(row, "clientCa"),
                ClientDepth = Int(row, "clientDepth") ?? 1,
                MaterialVersion = Int(row, "materialVersion") ?? 1,
                AppliedMaterialVersion = 0,
                Status = CertificateBindingStatuses.Pending,
                CreatedAt = context.Now,
                UpdatedAt = context.Now,
                CreatedBy = context.ActorId,
            });
        }

        foreach (var row in context.Clusters)
        {
            var oldId = ParseGuid(Text(row, "id"));
            var id = Guid.CreateVersion7();
            context.ClusterMap[oldId] = id;
            var tlsClientRef = Text(row, "tlsClientCertBindingId");

            db.GatewayUpstreamClusters.Add(new GatewayUpstreamCluster
            {
                Id = id,
                DeploymentId = context.DeploymentId,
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
                TlsVerify = BoolOrNull(row, "tlsVerify"),
                TlsClientCertBindingId = tlsClientRef is not null
                                  && context.CertificateMap.TryGetValue(ParseGuid(tlsClientRef), out var mappedCert)
                    ? mappedCert
                    : null,
                TlsCaCerts = Text(row, "tlsCaCerts"),
                CreatedAt = context.Now,
                UpdatedAt = context.Now,
                CreatedBy = context.ActorId,
            });
        }

        foreach (var row in context.Destinations)
        {
            if (Text(row, "clusterId") is not { } clusterRef
                || !context.ClusterMap.TryGetValue(ParseGuid(clusterRef), out var clusterId))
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
                CreatedAt = context.Now,
                UpdatedAt = context.Now,
            });
        }
    }
}
