namespace Cardo.Data.Entities;

/// <summary>
/// 部署内的业务应用。可选绑定一个 IdP 业务资源，承担授权受众语义；
/// 它不是 OIDC 客户端，也不是 APISIX service。
/// </summary>
public sealed class GatewayApplication
{
    public Guid Id { get; set; }

    public Guid EnvironmentId { get; set; } = Cardo.Shared.WorkspaceDefaults.DefaultEnvironmentId;

    public Guid DeploymentId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>绑定的业务资源标识符（urn:cardo:resource:&lt;slug&gt;）；public 应用可为空。</summary>
    public string? ResourceIdentifier { get; set; }

    /// <summary>停用即剔除其全部路由。</summary>
    public bool Enabled { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public GatewayDeployment? Deployment { get; set; }

    public ICollection<GatewayRoute> Routes { get; set; } = [];
}
