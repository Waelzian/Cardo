namespace Cardo.Data.Entities;

public static class PlatformAlertStates
{
    public const string Firing = "firing";
    public const string Resolved = "resolved";
}

public static class PlatformAlertSeverities
{
    public const string Info = "info";
    public const string Warning = "warning";
    public const string Critical = "critical";

    public static bool IsValid(string value) => value is Info or Warning or Critical;
}

public static class PlatformAlertKinds
{
    public const string GatewayDenyRate = "gateway_deny_rate";
    public const string GatewayRedisUnavailable = "gateway_redis_unavailable";
    public const string GatewayIdpUnavailable = "gateway_idp_unavailable";
    public const string GatewayRefreshFailure = "gateway_refresh_failure";
    public const string GatewayBreakerOpen = "gateway_breaker_open";
    public const string GatewayUnknownReason = "gateway_unknown_reason";
    public const string GatewayScrapeFailed = "gateway_scrape_failed";
    public const string GatewayDriftOpen = "gateway_drift_open";
    public const string GatewayOffline = "gateway_offline";
    public const string AgentOffline = "agent_offline";
    public const string CertificateExpiring = "certificate_expiring";
    public const string CertificateBindingFailed = "certificate_binding_failed";

    public static readonly IReadOnlyList<string> All =
    [
        GatewayDenyRate,
        GatewayRedisUnavailable,
        GatewayIdpUnavailable,
        GatewayRefreshFailure,
        GatewayBreakerOpen,
        GatewayUnknownReason,
        GatewayScrapeFailed,
        GatewayDriftOpen,
        GatewayOffline,
        AgentOffline,
        CertificateExpiring,
        CertificateBindingFailed,
    ];
}

/// <summary>
/// 平台内置观测告警事件：同一 (kind, subject_type, subject_id) 同时最多一个未恢复事件。
/// 与 server.alert_rules 的用户自定义指标告警分离，避免把网关/证书/Agent 信号塞进服务器规则。
/// </summary>
public sealed class PlatformAlertEvent
{
    public Guid Id { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string SubjectType { get; set; } = string.Empty;

    public string SubjectId { get; set; } = string.Empty;

    public string? SubjectName { get; set; }

    public string Severity { get; set; } = PlatformAlertSeverities.Warning;

    public string State { get; set; } = PlatformAlertStates.Firing;

    public string Summary { get; set; } = string.Empty;

    /// <summary>聚合值、阈值与跳转审计的过滤条件；不保存原始日志。</summary>
    public string Detail { get; set; } = "{}";

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset LastSeenAt { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }

    public DateTimeOffset? NotifiedAt { get; set; }

    public string? NotifyError { get; set; }
}

/// <summary>
/// 每部署每分钟的网关低基数聚合。只存聚合值与 reason 计数，不存 route/sub/client_id。
/// 由 Dapper 独占写入，保留 90 天。
/// </summary>
public sealed class GatewayMetricRollup
{
    public Guid DeploymentId { get; set; }

    /// <summary>实例 ID；历史回填行为 <see cref="Guid.Empty"/>，表示旧部署级数据。</summary>
    public Guid InstanceId { get; set; }

    public DateTimeOffset BucketAt { get; set; }

    public long Requests { get; set; }

    public long Allowed { get; set; }

    public long Denied { get; set; }

    public long RedisUnavailable { get; set; }

    public long IdpUnavailable { get; set; }

    public long RefreshOk { get; set; }

    public long RefreshFail { get; set; }

    public long RefreshLocked { get; set; }

    public long BreakerOpen { get; set; }

    public long MappingWriteFailed { get; set; }

    /// <summary>reason → 次数的 JSON 对象；reason 取值受 cardo-auth 枚举约束。</summary>
    public string ReasonCounts { get; set; } = "{}";

    public bool ScrapeOk { get; set; } = true;

    public string? Error { get; set; }
}
