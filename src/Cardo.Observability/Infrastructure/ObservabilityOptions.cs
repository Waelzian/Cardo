namespace Cardo.Observability.Infrastructure;

public sealed class SecurityAuditOptions
{
    public const string SectionName = "Observability:Audit";

    public int MaxRangeDays { get; set; } = 31;

    public int DefaultRangeHours { get; set; } = 24;

    public int DefaultLimit { get; set; } = 50;

    public int MaxLimit { get; set; } = 200;

    public int OperationsRetentionDays { get; set; } = 365;

    public int ExportMaxRows { get; set; } = 10_000;
}

public sealed class GatewayLogStoreOptions
{
    public const string SectionName = "Observability:LogStore";

    public bool Enabled { get; set; } = true;

    /// <summary>日志存储提供方：observer（VictoriaLogs / observe-gateway）或 clickhouse。</summary>
    public string Provider { get; set; } = "observer";

    public string Url { get; set; } = "http://127.0.0.1:4318";

    /// <summary>observe-gateway 查询只读 Bearer 口令（OBSERVE_M2M_TOKEN）。</summary>
    public string BearerToken { get; set; } = string.Empty;

    public string Database { get; set; } = "cardo";

    public string Table { get; set; } = "gateway_logs";

    public string Username { get; set; } = "cardo";

    public string Password { get; set; } = string.Empty;

    public int RetentionDays { get; set; } = 30;

    public int MaxRangeDays { get; set; } = 31;

    public int MaxLimit { get; set; } = 200;

    public int QueryTimeoutMs { get; set; } = 5000;
}

public sealed class GatewayMetricsOptions
{
    public const string SectionName = "Observability:Metrics";

    public bool Enabled { get; set; } = true;

    /// <summary>APISIX prometheus export server 路径；地址与端口来自实例端点。</summary>
    public string Path { get; set; } = "/apisix/prometheus/metrics";

    public int IntervalSeconds { get; set; } = 60;

    public int TimeoutMs { get; set; } = 3000;

    public int RetentionDays { get; set; } = 90;

    /// <summary>
    /// /metrics 抓取口令。为空时保持匿名（仅应在监听地址已限制为本机/内网时使用）；
    /// 配置后 Prometheus 必须以 Authorization: Bearer 携带该值。
    /// </summary>
    public string ScrapeToken { get; set; } = string.Empty;
}

public sealed class PlatformAlertOptions
{
    public const string SectionName = "Observability:Alerts";

    public bool Enabled { get; set; } = true;

    public int EvaluateSeconds { get; set; } = 30;

    public int WindowMinutes { get; set; } = 5;

    public int DenyRateMinRequests { get; set; } = 50;

    public double DenyRateThreshold { get; set; } = 0.5;

    public long RedisUnavailableThreshold { get; set; } = 5;

    public long IdpUnavailableThreshold { get; set; } = 5;

    public long RefreshFailureThreshold { get; set; } = 10;

    public int GatewayOfflineMinutes { get; set; } = 3;

    public int DriftOpenMinutes { get; set; } = 10;

    public int NotifyIntervalMinutes { get; set; } = 60;

    public int WebhookTimeoutMs { get; set; } = 5000;
}
