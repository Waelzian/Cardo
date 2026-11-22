namespace Cardo.Data.Entities;

public static class UpstreamLoadBalancers
{
    public const string RoundRobin = "roundrobin";
    public const string LeastConn = "least_conn";

    public static bool IsValid(string value) => value is RoundRobin or LeastConn;
}

public static class UpstreamPassHosts
{
    public const string Node = "node";
    public const string Rewrite = "rewrite";

    public static bool IsValid(string value) => value is Node or Rewrite;
}

/// <summary>部署内的上游集群。运行配置只保留目标地址与权重，目标实例 ID 留在管理表。</summary>
public sealed class GatewayUpstreamCluster
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>http / https。</summary>
    public string Scheme { get; set; } = "http";

    /// <summary>取值见 <see cref="UpstreamLoadBalancers"/>。</summary>
    public string LbType { get; set; } = UpstreamLoadBalancers.RoundRobin;

    /// <summary>取值见 <see cref="UpstreamPassHosts"/>。</summary>
    public string PassHost { get; set; } = UpstreamPassHosts.Node;

    /// <summary>pass_host=rewrite 时必填。</summary>
    public string? UpstreamHost { get; set; }

    public decimal ConnectTimeout { get; set; } = 6m;

    public decimal SendTimeout { get; set; } = 60m;

    public decimal ReadTimeout { get; set; } = 60m;

    public int Retries { get; set; } = 1;

    public bool HealthCheckEnabled { get; set; }

    public string HealthCheckPath { get; set; } = "/";

    public int HealthCheckInterval { get; set; } = 5;

    public int HealthCheckTimeout { get; set; } = 3;

    public int HealthCheckHealthy { get; set; } = 2;

    public int HealthCheckUnhealthy { get; set; } = 3;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public GatewayDeployment? Deployment { get; set; }

    public ICollection<GatewayDestination> Destinations { get; set; } = [];
}
