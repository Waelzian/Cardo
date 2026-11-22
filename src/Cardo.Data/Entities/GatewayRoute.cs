namespace Cardo.Data.Entities;

public static class RoutePathTypes
{
    public const string Exact = "exact";
    public const string Prefix = "prefix";

    public static bool IsValid(string value) => value is Exact or Prefix;
}

/// <summary>
/// 部署内的一条路由。ID 同时作为 APISIX route ID；名称在应用内唯一。
/// 管理状态即草稿，保存不编译、不生效。
/// </summary>
public sealed class GatewayRoute
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    public Guid ApplicationId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>空 = 所有 Host；支持精确与 *.example.com 通配。</summary>
    public List<string> Hosts { get; set; } = [];

    public string Path { get; set; } = "/";

    /// <summary>取值见 <see cref="RoutePathTypes"/>。</summary>
    public string PathType { get; set; } = RoutePathTypes.Prefix;

    /// <summary>空 = 所有方法。</summary>
    public List<string> Methods { get; set; } = [];

    public int Priority { get; set; }

    /// <summary>取值见 <see cref="RouteProtections"/>。</summary>
    public string Protection { get; set; } = RouteProtections.Bearer;

    /// <summary>必须属于应用绑定的资源；public 路由为空。</summary>
    public List<string> RequiredScopes { get; set; } = [];

    public Guid UpstreamClusterId { get; set; }

    /// <summary>受控插件目录实例的 JSON 对象。</summary>
    public string Plugins { get; set; } = "{}";

    public bool Enabled { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public GatewayDeployment? Deployment { get; set; }

    public GatewayApplication? Application { get; set; }

    public GatewayUpstreamCluster? UpstreamCluster { get; set; }
}
