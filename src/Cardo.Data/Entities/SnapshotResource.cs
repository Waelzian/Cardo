namespace Cardo.Data.Entities;

public static class SnapshotResourceKinds
{
    public const string Upstream = "upstream";
    public const string Route = "route";

    public static bool IsValid(string value) => value is Upstream or Route;
}

/// <summary>快照内的单个 APISIX 资源请求体。resource_id 即实体 UUID。</summary>
public sealed class SnapshotResource
{
    public Guid SnapshotId { get; set; }

    /// <summary>取值见 <see cref="SnapshotResourceKinds"/>。</summary>
    public string Kind { get; set; } = string.Empty;

    public string ResourceId { get; set; } = string.Empty;

    public string Body { get; set; } = "{}";

    public string Hash { get; set; } = string.Empty;

    /// <summary>依赖列表 [{kind,id}]。</summary>
    public string Dependencies { get; set; } = "[]";

    public ConfigSnapshot? Snapshot { get; set; }
}
