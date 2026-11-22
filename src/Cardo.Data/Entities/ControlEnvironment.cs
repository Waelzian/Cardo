namespace Cardo.Data.Entities;

/// <summary>
/// 环境只是网关部署的分组与阶段标签，不拥有配置。名称是部署名称的作用域与克隆边界；
/// 删除为软删除，要求没有未删除的部署。
/// </summary>
public sealed class ControlEnvironment
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public int SortOrder { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public ICollection<GatewayDeployment> Deployments { get; set; } = [];
}
