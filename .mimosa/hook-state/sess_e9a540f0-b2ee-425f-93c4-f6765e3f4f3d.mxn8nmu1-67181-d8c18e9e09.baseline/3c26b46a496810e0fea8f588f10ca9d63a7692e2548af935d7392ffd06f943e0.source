using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Infrastructure;

/// <summary>上游集群保存期规则：算法、hash、健康检查、连接池、慢启动与上游 TLS。</summary>
public static class ClusterRules
{
    public static ClusterValues Validate(ClusterUpsertRequest request)
    {
        var name = GatewayValidation.RequiredText(request.Name, 100, "上游名称");
        var scheme = request.Scheme?.Trim().ToLowerInvariant() ?? string.Empty;

        if (!UpstreamSchemes.IsValid(scheme))
        {
            throw BusinessErrorException.Invalid(
                "invalid_scheme",
                "上游协议只能是 http、https、grpc、grpcs、ws、wss、kafka、tcp、udp 或 tls。");
        }

        var lbType = request.LbType?.Trim().ToLowerInvariant() ?? string.Empty;

        if (!UpstreamLoadBalancers.IsValid(lbType))
        {
            throw BusinessErrorException.Invalid(
                "invalid_lb",
                "负载均衡只能是 roundrobin、least_conn、chash 或 ewma。");
        }

        var hashOn = string.IsNullOrWhiteSpace(request.HashOn)
            ? null
            : request.HashOn.Trim().ToLowerInvariant();

        if (hashOn is not null && !UpstreamHashOns.IsValid(hashOn))
        {
            throw BusinessErrorException.Invalid("invalid_hash_on", "hash_on 只能是 vars、header、cookie 或 consumer。");
        }

        var hashKey = GatewayValidation.OptionalText(request.HashKey, 255, "hash key");

        if (lbType == UpstreamLoadBalancers.ConsistentHash)
        {
            if (hashOn is null)
            {
                throw BusinessErrorException.Invalid("missing_hash_on", "chash 必须选择 hash_on。");
            }

            if (hashOn != UpstreamHashOns.Consumer && string.IsNullOrWhiteSpace(hashKey))
            {
                throw BusinessErrorException.Invalid("missing_hash_key", "chash 必须填写 hash key（hash_on=consumer 除外）。");
            }
        }
        else
        {
            hashOn = null;
            hashKey = null;
        }

        if (request.WarmUpEnabled && lbType != UpstreamLoadBalancers.RoundRobin)
        {
            throw BusinessErrorException.Invalid("warm_up_requires_roundrobin", "慢启动只支持 roundrobin。");
        }

        var passHost = request.PassHost?.Trim().ToLowerInvariant() ?? string.Empty;

        if (!UpstreamPassHosts.IsValid(passHost))
        {
            throw BusinessErrorException.Invalid("invalid_pass_host", "pass_host 只能是 pass、node 或 rewrite。");
        }

        var upstreamHost = GatewayValidation.OptionalText(request.UpstreamHost, 255, "上游 Host");

        if (passHost == UpstreamPassHosts.Rewrite && upstreamHost is null)
        {
            throw BusinessErrorException.Invalid("missing_upstream_host", "pass_host=rewrite 时必须填写上游 Host。");
        }

        if (upstreamHost is not null && !IsValidHost(upstreamHost))
        {
            throw BusinessErrorException.Invalid("invalid_upstream_host", "上游 Host 不是合法主机名。");
        }

        ValidateTimeout(request.ConnectTimeout, "连接超时");
        ValidateTimeout(request.SendTimeout, "发送超时");
        ValidateTimeout(request.ReadTimeout, "读取超时");

        if (request.RetryTimeout is { } retryTimeout
            && (retryTimeout < 0 || retryTimeout > 999.999m))
        {
            throw BusinessErrorException.Invalid("invalid_retry_timeout", "重试总超时需在 0 到 999.999 秒之间。");
        }

        if (request.Retries is < 0 or > 5)
        {
            throw BusinessErrorException.Invalid("invalid_retries", "重试次数需在 0 到 5 之间。");
        }

        var healthType = string.IsNullOrWhiteSpace(request.HealthCheckType)
            ? HealthCheckTypes.DefaultForScheme(scheme)
            : request.HealthCheckType.Trim().ToLowerInvariant();

        if (!HealthCheckTypes.IsValid(healthType))
        {
            throw BusinessErrorException.Invalid("invalid_health_type", "健康检查类型只能是 http、https 或 tcp。");
        }

        if ((request.HealthCheckEnabled || request.PassiveHealthCheckEnabled)
            && !HealthCheckTypes.IsAllowedForScheme(scheme, healthType))
        {
            throw BusinessErrorException.Invalid(
                "health_check_scheme_mismatch",
                scheme == UpstreamSchemes.Udp
                    ? "UDP 上游不支持主动/被动健康检查。"
                    : $"上游 scheme={scheme} 不能使用 {healthType} 健康检查；"
                      + $"请使用 {HealthCheckTypes.DefaultForScheme(scheme)} 或兼容类型。");
        }

        var healthPath = GatewayValidation.OptionalText(request.HealthCheckPath, 255, "健康检查路径") ?? "/";

        if (healthType is HealthCheckTypes.Http or HealthCheckTypes.Https && !healthPath.StartsWith('/'))
        {
            throw BusinessErrorException.Invalid("invalid_health_path", "健康检查路径必须以 / 开头。");
        }

        if (request.HealthCheckInterval is < 1 or > 3600
            || request.HealthCheckTimeout is < 1 or > 3600)
        {
            throw BusinessErrorException.Invalid("invalid_health_interval", "健康检查间隔与超时需在 1 到 3600 秒之间。");
        }

        if (request.HealthCheckHealthy is < 1 or > 254 || request.HealthCheckUnhealthy is < 1 or > 254)
        {
            throw BusinessErrorException.Invalid("invalid_health_threshold", "健康/不健康阈值需在 1 到 254 之间。");
        }

        if (request.PassiveHealthCheckEnabled && !request.HealthCheckEnabled)
        {
            throw BusinessErrorException.Invalid("passive_requires_active", "被动健康检查必须与主动检查同时启用。");
        }

        var passiveHealthyStatuses = NormalizeStatuses(request.PassiveHealthyHttpStatuses, "被动健康状态码");
        var passiveUnhealthyStatuses = NormalizeStatuses(request.PassiveUnhealthyHttpStatuses, "被动不健康状态码");

        if (request.PassiveHealthySuccesses is < 0 or > 254
            || request.PassiveUnhealthyHttpFailures is < 0 or > 254
            || request.PassiveUnhealthyTcpFailures is < 0 or > 254
            || request.PassiveUnhealthyTimeouts is < 0 or > 254)
        {
            throw BusinessErrorException.Invalid("invalid_passive_threshold", "被动健康检查阈值需在 0 到 254 之间。");
        }

        if (request.KeepalivePoolSize is < 1 or > 10000)
        {
            throw BusinessErrorException.Invalid("invalid_keepalive_pool", "连接池大小需在 1 到 10000 之间。");
        }

        if (request.KeepalivePoolIdleTimeout is < 0 or > 3600)
        {
            throw BusinessErrorException.Invalid("invalid_keepalive_idle", "连接池空闲超时需在 0 到 3600 秒之间。");
        }

        if (request.KeepalivePoolRequests is < 1 or > 1000000)
        {
            throw BusinessErrorException.Invalid("invalid_keepalive_requests", "连接池单连接请求数需在 1 到 1000000 之间。");
        }

        if (request.WarmUpSeconds is < 1 or > 3600)
        {
            throw BusinessErrorException.Invalid("invalid_warm_up", "慢启动时长需在 1 到 3600 秒之间。");
        }

        if (request.WarmUpMinWeightPercent is < 1 or > 100)
        {
            throw BusinessErrorException.Invalid("invalid_warm_up", "慢启动最小权重百分比需在 1 到 100 之间。");
        }

        var ca = string.IsNullOrWhiteSpace(request.TlsCaCerts) ? null : request.TlsCaCerts.Trim();

        if (ca is not null && !ca.Contains("BEGIN CERTIFICATE", StringComparison.Ordinal))
        {
            throw BusinessErrorException.Invalid("invalid_ca_certs", "上游 CA 必须是 PEM 证书。");
        }

        return new ClusterValues(
            name,
            GatewayValidation.OptionalText(request.Description, 500, "上游描述"),
            scheme,
            lbType,
            hashOn,
            hashKey,
            passHost,
            upstreamHost,
            request.ConnectTimeout,
            request.SendTimeout,
            request.ReadTimeout,
            request.Retries,
            request.RetryTimeout,
            request.HealthCheckEnabled,
            healthType,
            healthPath,
            request.HealthCheckInterval,
            request.HealthCheckTimeout,
            request.HealthCheckHealthy,
            request.HealthCheckUnhealthy,
            request.PassiveHealthCheckEnabled,
            passiveHealthyStatuses,
            passiveUnhealthyStatuses,
            request.PassiveHealthySuccesses,
            request.PassiveUnhealthyHttpFailures,
            request.PassiveUnhealthyTcpFailures,
            request.PassiveUnhealthyTimeouts,
            request.KeepalivePoolSize,
            request.KeepalivePoolIdleTimeout,
            request.KeepalivePoolRequests,
            request.WarmUpEnabled,
            request.WarmUpSeconds,
            request.WarmUpMinWeightPercent,
            request.TlsVerify,
            request.TlsClientCertBindingId,
            ca);
    }

    private static List<int> NormalizeStatuses(IReadOnlyList<int>? values, string label)
    {
        var result = (values ?? [])
            .Distinct()
            .ToList();

        if (result.Any(x => x is < 200 or > 599))
        {
            throw BusinessErrorException.Invalid("invalid_http_status", $"{label}需在 200 到 599 之间。");
        }

        return result;
    }

    private static void ValidateTimeout(decimal value, string field)
    {
        if (value <= 0 || value > 999.999m)
        {
            throw BusinessErrorException.Invalid("invalid_timeout", $"{field}需在 0.001 到 999.999 秒之间。");
        }
    }

    private static bool IsValidHost(string host)
        => host.Length is > 0 and <= 255
           && !host.Contains("://", StringComparison.Ordinal)
           && !host.Contains('/', StringComparison.Ordinal)
           && (System.Net.IPAddress.TryParse(host, out _)
               || host.All(ch => char.IsLetterOrDigit(ch) || ch is '-' or '.' or ':'));
}

public sealed record ClusterValues(
    string Name,
    string? Description,
    string Scheme,
    string LbType,
    string? HashOn,
    string? HashKey,
    string PassHost,
    string? UpstreamHost,
    decimal ConnectTimeout,
    decimal SendTimeout,
    decimal ReadTimeout,
    int Retries,
    decimal? RetryTimeout,
    bool HealthCheckEnabled,
    string HealthCheckType,
    string HealthCheckPath,
    int HealthCheckInterval,
    int HealthCheckTimeout,
    int HealthCheckHealthy,
    int HealthCheckUnhealthy,
    bool PassiveHealthCheckEnabled,
    List<int> PassiveHealthyHttpStatuses,
    List<int> PassiveUnhealthyHttpStatuses,
    int PassiveHealthySuccesses,
    int PassiveUnhealthyHttpFailures,
    int PassiveUnhealthyTcpFailures,
    int PassiveUnhealthyTimeouts,
    int KeepalivePoolSize,
    decimal KeepalivePoolIdleTimeout,
    int KeepalivePoolRequests,
    bool WarmUpEnabled,
    int WarmUpSeconds,
    int WarmUpMinWeightPercent,
    bool? TlsVerify,
    Guid? TlsClientCertBindingId,
    string? TlsCaCerts);
