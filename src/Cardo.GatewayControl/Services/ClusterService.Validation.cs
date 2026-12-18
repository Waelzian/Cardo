using Cardo.Certificates.Abstractions;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class ClusterService
{
    private async Task ValidateTlsCertificateAsync(
        Guid? certificateId,
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        if (certificateId is not { } id)
        {
            return;
        }

        var binding = await db.GatewayCertificateBindings
                          .FirstOrDefaultAsync(
                              x => x.Id == id
                                   && x.DeploymentId == deploymentId
                                   && x.EnvironmentId == envContext.EnvironmentId,
                              cancellationToken)
                      ?? throw BusinessErrorException.Invalid(
                          "invalid_client_certificate",
                          "客户端证书绑定不存在或不属于该部署。");

        if (binding.Usage != CertificateUsages.Client)
        {
            throw BusinessErrorException.Invalid(
                "client_certificate_usage",
                $"证书绑定 {binding.Name} 不是 client 用途，不能用于上游 mTLS。");
        }

        var certificate = await certificates.FindAsync(binding.CertificateId, cancellationToken);

        if (certificate is null
            || certificate.MaterialVersion <= 0
            || certificate.Status is CertificateStatuses.Pending or CertificateStatuses.Failed)
        {
            throw BusinessErrorException.Invalid(
                "invalid_client_certificate",
                "客户端证书尚未签发或材料不可用。");
        }
    }

    private static void ValidateTimeout(decimal value, string field)
    {
        if (value <= 0 || value > 999.999m)
        {
            throw BusinessErrorException.Invalid("invalid_timeout", $"{field}需在 0.001 到 999.999 秒之间。");
        }
    }

    private static (string Host, int Port, int Weight) ValidateDestination(
        string? hostValue,
        int port,
        int weight)
    {
        var host = GatewayValidation.RequiredText(hostValue, 255, "目标地址");

        if (!IsValidHost(host))
        {
            throw BusinessErrorException.Invalid("invalid_host", "目标地址必须是 IP 或主机名，不含协议与端口。");
        }

        if (port is < 1 or > 65535)
        {
            throw BusinessErrorException.Invalid("invalid_port", "端口需在 1 到 65535 之间。");
        }

        if (weight is < 1 or > 1000)
        {
            throw BusinessErrorException.Invalid("invalid_weight", "权重需在 1 到 1000 之间。");
        }

        return (host, port, weight);
    }

    private static bool IsValidHost(string host)
        => GatewayValidation.IsHostname(host);

    private static void Apply(GatewayUpstreamCluster cluster, ClusterValues values, DateTimeOffset now)
    {
        cluster.Name = values.Name;
        cluster.Description = values.Description;
        cluster.Scheme = values.Scheme;
        cluster.LbType = values.LbType;
        cluster.HashOn = values.HashOn;
        cluster.HashKey = values.HashKey;
        cluster.PassHost = values.PassHost;
        cluster.UpstreamHost = values.UpstreamHost;
        cluster.ConnectTimeout = values.ConnectTimeout;
        cluster.SendTimeout = values.SendTimeout;
        cluster.ReadTimeout = values.ReadTimeout;
        cluster.Retries = values.Retries;
        cluster.RetryTimeout = values.RetryTimeout;
        cluster.HealthCheckEnabled = values.HealthCheckEnabled;
        cluster.HealthCheckType = values.HealthCheckType;
        cluster.HealthCheckPath = values.HealthCheckPath;
        cluster.HealthCheckInterval = values.HealthCheckInterval;
        cluster.HealthCheckTimeout = values.HealthCheckTimeout;
        cluster.HealthCheckHealthy = values.HealthCheckHealthy;
        cluster.HealthCheckUnhealthy = values.HealthCheckUnhealthy;
        cluster.PassiveHealthCheckEnabled = values.PassiveHealthCheckEnabled;
        cluster.PassiveHealthyHttpStatuses = [.. values.PassiveHealthyHttpStatuses];
        cluster.PassiveUnhealthyHttpStatuses = [.. values.PassiveUnhealthyHttpStatuses];
        cluster.PassiveHealthySuccesses = values.PassiveHealthySuccesses;
        cluster.PassiveUnhealthyHttpFailures = values.PassiveUnhealthyHttpFailures;
        cluster.PassiveUnhealthyTcpFailures = values.PassiveUnhealthyTcpFailures;
        cluster.PassiveUnhealthyTimeouts = values.PassiveUnhealthyTimeouts;
        cluster.KeepalivePoolSize = values.KeepalivePoolSize;
        cluster.KeepalivePoolIdleTimeout = values.KeepalivePoolIdleTimeout;
        cluster.KeepalivePoolRequests = values.KeepalivePoolRequests;
        cluster.WarmUpEnabled = values.WarmUpEnabled;
        cluster.WarmUpSeconds = values.WarmUpSeconds;
        cluster.WarmUpMinWeightPercent = values.WarmUpMinWeightPercent;
        cluster.TlsVerify = values.TlsVerify;
        cluster.TlsClientCertBindingId = values.TlsClientCertBindingId;
        cluster.TlsCaCerts = values.TlsCaCerts;
        cluster.UpdatedAt = now;
    }

    private async Task EnsureNameAvailableAsync(
        Guid deploymentId,
        Guid? excludeId,
        string name,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayUpstreamClusters.AnyAsync(
            x => x.DeploymentId == deploymentId
                 && x.EnvironmentId == envContext.EnvironmentId
                 && x.Name == name
                 && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("duplicate_cluster", "该部署下已存在同名上游集群。");
        }
    }

    private async Task EnsureDestinationAvailableAsync(
        Guid clusterId,
        Guid? excludeId,
        string host,
        int port,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayDestinations.AnyAsync(
            x => x.ClusterId == clusterId
                 && x.Host == host
                 && x.Port == port
                 && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("duplicate_destination", "该集群已存在相同地址与端口的目标。");
        }
    }
}
