namespace Cardo.Data.Entities;

/// <summary>
/// 部署级插件元数据（APISIX plugin_metadata）：每个插件在部署内一份，
/// 保存后随草稿编译进快照，发布时写入 Admin API。
/// </summary>
public sealed class GatewayPluginMetadata
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    /// <summary>APISIX 插件名；不含 stream: 前缀。</summary>
    public string PluginName { get; set; } = string.Empty;

    /// <summary>元数据对象；不含 id 与 _meta。</summary>
    public string Body { get; set; } = "{}";

    public string Hash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? UpdatedBy { get; set; }

    public GatewayDeployment? Deployment { get; set; }
}
