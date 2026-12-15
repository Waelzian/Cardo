using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class CloneService
{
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
                TlsClientCertBindingId = cluster.TlsClientCertBindingId is { } certId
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
        var bindings = await db.GatewayCertificateBindings
            .Where(x => x.DeploymentId == sourceId)
            .ToListAsync(cancellationToken);

        var map = new Dictionary<Guid, Guid>();

        foreach (var binding in bindings)
        {
            var newId = Guid.CreateVersion7();
            map[binding.Id] = newId;

            db.GatewayCertificateBindings.Add(new GatewayCertificateBinding
            {
                Id = newId,
                DeploymentId = targetId,
                CertificateId = binding.CertificateId,
                Name = binding.Name,
                Usage = binding.Usage,
                Snis = [.. binding.Snis],
                SslProtocols = [.. binding.SslProtocols],
                ClientCa = binding.ClientCa,
                ClientDepth = binding.ClientDepth,
                MaterialVersion = binding.MaterialVersion,
                AppliedMaterialVersion = 0,
                Status = CertificateBindingStatuses.Pending,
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
}
