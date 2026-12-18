namespace Cardo.Data.Entities;

/// <summary>上游目标实例。同一集群内 (host, port) 唯一；停用即从节点表移除。</summary>
public sealed class GatewayDestination
{
    public Guid Id { get; set; }

    public Guid EnvironmentId { get; set; } = Cardo.Shared.WorkspaceDefaults.DefaultEnvironmentId;

    public Guid ClusterId { get; set; }

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; }

    public int Weight { get; set; } = 1;

    public bool Enabled { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public GatewayUpstreamCluster? Cluster { get; set; }
}
