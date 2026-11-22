namespace Cardo.Data.Entities;

/// <summary>
/// 部署当前受管资源的读回集合。只保存带 managed-by=cardo 标签的资源；
/// 键为 deployment_id + kind + resource_id。
/// </summary>
public sealed class ObservedResource
{
    public Guid DeploymentId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string ResourceId { get; set; } = string.Empty;

    public string Body { get; set; } = "{}";

    public string Hash { get; set; } = string.Empty;

    public long? ModifiedIndex { get; set; }

    public DateTimeOffset ObservedAt { get; set; }
}
