namespace Cardo.Data.Entities;

/// <summary>物理网关对项目环境的授权边界：限定可用域名、路径前缀及高阶能力。</summary>
public sealed class GatewayEnvironmentGrant
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    public Guid EnvironmentId { get; set; }

    public List<string> AllowedHostnames { get; set; } = ["*"];

    public List<string> AllowedPathPrefixes { get; set; } = [];

    public bool AllowStreamRoutes { get; set; } = true;

    public bool AllowNativeResources { get; set; } = true;

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset UpdatedAtUtc { get; set; }

    public Guid? CreatedByUserId { get; set; }

    public GatewayDeployment? Deployment { get; set; }

    public WorkspaceEnvironment? Environment { get; set; }
}
