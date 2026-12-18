namespace Cardo.Data.Entities;

/// <summary>物理节点对项目环境的部署授权与沙箱/配额边界。</summary>
public sealed class NodeEnvironmentGrant
{
    public Guid Id { get; set; }

    public Guid NodeId { get; set; }

    public Guid EnvironmentId { get; set; }

    public bool AllowHostNetwork { get; set; }

    public bool AllowProcessApps { get; set; }

    public List<string> AllowedBindPaths { get; set; } = [];

    public int? MaxDeployments { get; set; }

    public double? MaxCpuCores { get; set; }

    public long? MaxMemoryBytes { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    public Guid? CreatedByUserId { get; set; }

    public ServerNode? Node { get; set; }

    public WorkspaceEnvironment? Environment { get; set; }
}
