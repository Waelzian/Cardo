namespace Cardo.Data.Entities;

public static class RouteKinds
{
    public const string Http = "http";
    public const string Stream = "stream";

    public static bool IsValid(string value) => value is Http or Stream;
}

public static class RoutePathTypes
{
    public const string Exact = "exact";
    public const string Prefix = "prefix";
    public const string Regex = "regex";
    public const string Parameterized = "parameterized";

    public static bool IsValid(string value) => value is Exact or Prefix or Regex or Parameterized;

    public static bool IsRegexLike(string value) => value is Regex or Parameterized;
}

/// <summary>路由路径项：值 + 类型。regex 与 parameterized 在编译期转成 vars 正则。</summary>
public sealed record RoutePathDefinition(string Value, string Type);

/// <summary>
/// 部署内的一条路由。ID 同时作为 APISIX route / stream_route ID；名称在应用内唯一。
/// kind 决定字段组与编译目标；管理状态即草稿，保存不编译、不生效。
/// </summary>
public sealed class GatewayRoute
{
    public Guid Id { get; set; }

    public Guid EnvironmentId { get; set; } = Cardo.Shared.WorkspaceDefaults.DefaultEnvironmentId;

    public Guid DeploymentId { get; set; }

    public Guid ApplicationId { get; set; }

    /// <summary>取值见 <see cref="RouteKinds"/>。</summary>
    public string Kind { get; set; } = RouteKinds.Http;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>空 = 所有 Host；支持精确与 *.example.com 通配。</summary>
    public List<string> Hosts { get; set; } = [];

    /// <summary>JSON 数组 [{value,type}]，type 取值见 <see cref="RoutePathTypes"/>。</summary>
    public string Paths { get; set; } = "[]";

    /// <summary>JSON 数组 [{subject,operator,value}]，编译为 lua-resty-expr。</summary>
    public string Vars { get; set; } = "[]";

    /// <summary>来源网段；空 = 不限。</summary>
    public List<string> RemoteAddrs { get; set; } = [];

    /// <summary>空 = 所有方法。</summary>
    public List<string> Methods { get; set; } = [];

    /// <summary>JSON 对象 {"GET":["orders:read"]}；仅 bearer 使用，方法级 Scope。</summary>
    public string MethodScopes { get; set; } = "{}";

    public int Priority { get; set; }

    public bool EnableWebsocket { get; set; }

    /// <summary>取值见 <see cref="RouteProtections"/>；stream 只允许 anonymous。</summary>
    public string Protection { get; set; } = RouteProtections.Bearer;

    public Guid? UpstreamClusterId { get; set; }

    /// <summary>JSON {"rules":[{"vars":[...],"targets":[{"clusterId":"...","weight":100}]}]}。</summary>
    public string TrafficSplit { get; set; } = "{}";

    /// <summary>L4 监听地址；空由 APISIX 使用全部地址。</summary>
    public string? ServerAddr { get; set; }

    /// <summary>L4 监听端口；面板必填。</summary>
    public int? ServerPort { get; set; }

    /// <summary>L4 来源地址。</summary>
    public string? RemoteAddr { get; set; }

    /// <summary>L4 SNI 单选匹配。</summary>
    public string? Sni { get; set; }

    /// <summary>L4 SNI 多值匹配。</summary>
    public List<string> Snis { get; set; } = [];

    public bool TlsPassthrough { get; set; }

    /// <summary>受控插件目录实例的 JSON 对象。</summary>
    public string Plugins { get; set; } = "{}";

    public bool Enabled { get; set; } = true;

    /// <summary>来源标签：node / deployment / container / manual；一键暴露写入。</summary>
    public string? SourceType { get; set; }

    /// <summary>来源对象标识：节点 ID、部署 ID 或容器 ID。</summary>
    public string? SourceId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public GatewayDeployment? Deployment { get; set; }

    public GatewayApplication? Application { get; set; }

    public GatewayUpstreamCluster? UpstreamCluster { get; set; }

    public ICollection<GatewayRouteConsumerBinding> ConsumerBindings { get; set; } = [];
}

/// <summary>
/// api_key 路由的消费者绑定：逐行恰好指向一个消费者或一个消费者组。
/// 同一路由只允许一种绑定模式，由服务层校验；不同行共享同一模式。
/// </summary>
public sealed class GatewayRouteConsumerBinding
{
    public Guid Id { get; set; }

    public Guid RouteId { get; set; }

    public Guid? ConsumerId { get; set; }

    public Guid? ConsumerGroupId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public GatewayRoute? Route { get; set; }

    public GatewayConsumer? Consumer { get; set; }

    public GatewayConsumerGroup? ConsumerGroup { get; set; }
}

public static class RouteBindingModes
{
    public const string Consumer = "consumer";
    public const string Group = "group";
}
