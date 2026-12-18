namespace Cardo.Data.Entities;

public static class UpstreamLoadBalancers
{
    public const string RoundRobin = "roundrobin";
    public const string LeastConn = "least_conn";
    public const string ConsistentHash = "chash";
    public const string Ewma = "ewma";

    public static bool IsValid(string value)
        => value is RoundRobin or LeastConn or ConsistentHash or Ewma;
}

public static class UpstreamHashOns
{
    public const string Vars = "vars";
    public const string Header = "header";
    public const string Cookie = "cookie";
    public const string Consumer = "consumer";

    public static bool IsValid(string value) => value is Vars or Header or Cookie or Consumer;
}

public static class UpstreamSchemes
{
    public const string Http = "http";
    public const string Https = "https";
    public const string Grpc = "grpc";
    public const string Grpcs = "grpcs";
    public const string Ws = "ws";
    public const string Wss = "wss";
    public const string Kafka = "kafka";
    public const string Tcp = "tcp";
    public const string Udp = "udp";
    public const string Tls = "tls";

    public static bool IsValid(string value)
        => value is Http or Https or Grpc or Grpcs or Ws or Wss or Kafka or Tcp or Udp or Tls;

    public static bool IsHttpRouteScheme(string value)
        => value is Http or Https or Grpc or Grpcs or Ws or Wss or Kafka;

    public static bool IsStreamRouteScheme(string value) => value is Tcp or Udp or Tls;
}

public static class UpstreamPassHosts
{
    public const string Pass = "pass";
    public const string Node = "node";
    public const string Rewrite = "rewrite";

    public static bool IsValid(string value) => value is Pass or Node or Rewrite;
}

public static class HealthCheckTypes
{
    public const string Http = "http";
    public const string Https = "https";
    public const string Tcp = "tcp";

    public static bool IsValid(string value) => value is Http or Https or Tcp;

    /// <summary>按上游 scheme 选择默认健康检查类型。</summary>
    public static string DefaultForScheme(string scheme) => scheme switch
    {
        UpstreamSchemes.Https or UpstreamSchemes.Grpcs or UpstreamSchemes.Wss => Https,
        UpstreamSchemes.Tcp or UpstreamSchemes.Tls or UpstreamSchemes.Kafka => Tcp,
        _ => Http,
    };

    /// <summary>UDP 不支持主动健康检查；其余 scheme 只允许能实际探测的类型。</summary>
    public static bool IsAllowedForScheme(string scheme, string type) => scheme switch
    {
        UpstreamSchemes.Udp => false,
        UpstreamSchemes.Tcp or UpstreamSchemes.Tls or UpstreamSchemes.Kafka => type == Tcp,
        UpstreamSchemes.Https or UpstreamSchemes.Grpcs or UpstreamSchemes.Wss =>
            type is Https or Tcp,
        _ => type is Http or Https or Tcp,
    };
}

/// <summary>部署内的上游集群。运行配置只保留目标地址与权重，目标实例 ID 留在管理表。</summary>
public sealed class GatewayUpstreamCluster
{
    public Guid Id { get; set; }

    public Guid EnvironmentId { get; set; } = Cardo.Shared.WorkspaceDefaults.DefaultEnvironmentId;

    public Guid DeploymentId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>取值见 <see cref="UpstreamSchemes"/>。</summary>
    public string Scheme { get; set; } = UpstreamSchemes.Http;

    /// <summary>取值见 <see cref="UpstreamLoadBalancers"/>。</summary>
    public string LbType { get; set; } = UpstreamLoadBalancers.RoundRobin;

    /// <summary>chash 时使用；取值见 <see cref="UpstreamHashOns"/>。</summary>
    public string? HashOn { get; set; }

    /// <summary>chash 的 key；hash_on=consumer 时可空。</summary>
    public string? HashKey { get; set; }

    /// <summary>取值见 <see cref="UpstreamPassHosts"/>。</summary>
    public string PassHost { get; set; } = UpstreamPassHosts.Node;

    /// <summary>pass_host=rewrite 时必填。</summary>
    public string? UpstreamHost { get; set; }

    public decimal ConnectTimeout { get; set; } = 6m;

    public decimal SendTimeout { get; set; } = 60m;

    public decimal ReadTimeout { get; set; } = 60m;

    public int Retries { get; set; } = 1;

    public decimal? RetryTimeout { get; set; }

    // ---- 主动健康检查 ----
    public bool HealthCheckEnabled { get; set; }

    /// <summary>取值见 <see cref="HealthCheckTypes"/>。</summary>
    public string HealthCheckType { get; set; } = HealthCheckTypes.Http;

    public string HealthCheckPath { get; set; } = "/";

    public int HealthCheckInterval { get; set; } = 5;

    public int HealthCheckTimeout { get; set; } = 3;

    public int HealthCheckHealthy { get; set; } = 2;

    public int HealthCheckUnhealthy { get; set; } = 3;

    // ---- 被动健康检查（必须与主动同时存在）----
    public bool PassiveHealthCheckEnabled { get; set; }

    public List<int> PassiveHealthyHttpStatuses { get; set; } = [200, 201, 202, 204, 206, 301, 302, 303, 304, 307, 308];

    public List<int> PassiveUnhealthyHttpStatuses { get; set; } = [429, 500, 503];

    public int PassiveHealthySuccesses { get; set; } = 5;

    public int PassiveUnhealthyHttpFailures { get; set; } = 5;

    public int PassiveUnhealthyTcpFailures { get; set; } = 2;

    public int PassiveUnhealthyTimeouts { get; set; } = 3;

    // ---- 连接池 ----
    public int KeepalivePoolSize { get; set; } = 320;

    public decimal KeepalivePoolIdleTimeout { get; set; } = 60m;

    public int KeepalivePoolRequests { get; set; } = 1000;

    // ---- 慢启动，仅 roundrobin ----
    public bool WarmUpEnabled { get; set; }

    public int WarmUpSeconds { get; set; } = 60;

    public int WarmUpMinWeightPercent { get; set; } = 10;

    // ---- 上游 TLS ----
    public bool? TlsVerify { get; set; }

    /// <summary>必须引用 usage=client 且同部署的证书绑定。</summary>
    public Guid? TlsClientCertBindingId { get; set; }

    /// <summary>PEM 形式的可信 CA；换行分隔多张证书。</summary>
    public string? TlsCaCerts { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public GatewayDeployment? Deployment { get; set; }

    public GatewayCertificateBinding? TlsClientCertificateBinding { get; set; }

    public ICollection<GatewayDestination> Destinations { get; set; } = [];
}
