namespace Cardo.GatewayControl.Apisix;

/// <summary>
/// 网关日志管道编译参数：APISIX log 阶段采样后批量写入 ClickHouse。
/// sink 口令只以占位符进入快照，真实值进入 snapshot_secrets。
/// </summary>
public sealed class GatewayLogOptions
{
    public const string SectionName = "Gateway:LogPipeline";

    public bool Enabled { get; set; } = true;

    /// <summary>APISIX 容器内可达的 ClickHouse HTTP 地址。</summary>
    public string SinkUrl { get; set; } = "http://clickhouse:8123";

    public string Database { get; set; } = "cardo";

    public string Table { get; set; } = "gateway_logs";

    /// <summary>实时流表：大屏使用的 24h 表；与审计表分开，允许记录客户端 IP。</summary>
    public GatewayStreamLogOptions Stream { get; set; } = new();

    /// <summary>系统注入的 real-ip 配置；保证日志与流表拿到代理链中的客户端地址。</summary>
    public GatewayRealIpOptions RealIp { get; set; } = new();

    public string Username { get; set; } = "cardo";

    public string Password { get; set; } = string.Empty;

    /// <summary>放行请求的采样率。</summary>
    public double SampleAllow { get; set; } = 0.01;

    /// <summary>拒绝请求的基础采样率；always_reasons 之外的按此比例。</summary>
    public double SampleDenied { get; set; } = 0.05;

    public int FirstNPerWindow { get; set; } = 3;

    public int WindowSeconds { get; set; } = 60;

    public int BucketPerSecond { get; set; } = 20;

    public int BatchSize { get; set; } = 100;

    public int FlushIntervalMs { get; set; } = 2000;

    public int ConnectTimeoutMs { get; set; } = 200;

    public int ReadTimeoutMs { get; set; } = 500;

    public int MaxBuffer { get; set; } = 1000;
}

/// <summary>实时流表参数：安全拦截 100% 写入，正常流量按 <see cref="SampleAllow"/> 采样。</summary>
public sealed class GatewayStreamLogOptions
{
    public bool Enabled { get; set; } = true;

    public string Table { get; set; } = "gateway_access_stream";

    /// <summary>正常流量采样率；默认全量，高并发可降到 0.1。</summary>
    public double SampleAllow { get; set; } = 1;

    public int BatchSize { get; set; } = 200;

    /// <summary>流表微批间隔；默认 500ms，保证大屏 1s 查询窗口不会漏数。</summary>
    public int FlushIntervalMs { get; set; } = 500;

    public int MaxBuffer { get; set; } = 2000;
}

/// <summary>
/// real-ip 系统插件参数。默认从 X-Forwarded-For 取地址，并把回环/私网当作可信代理；
/// 部署在 Cloudflare 后面时把 Source 改为 http_cf_connecting_ip 并追加其出口网段。
/// </summary>
public sealed class GatewayRealIpOptions
{
    public bool Enabled { get; set; } = true;

    public string Source { get; set; } = "http_x_forwarded_for";

    public string[] TrustedAddresses { get; set; } =
    [
        "127.0.0.0/8",
        "10.0.0.0/8",
        "172.16.0.0/12",
        "192.168.0.0/16",
        "::1/128",
    ];

    public bool Recursive { get; set; } = true;
}
