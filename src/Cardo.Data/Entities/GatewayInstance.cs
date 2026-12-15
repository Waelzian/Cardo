namespace Cardo.Data.Entities;

public static class GatewayInstanceRoles
{
    public const string Primary = "primary";
    public const string Member = "member";

    public static bool IsValid(string value) => value is Primary or Member;
}

public static class GatewayAgentModes
{
    public const string External = "external";
    public const string Sidecar = "sidecar";
    public const string None = "none";

    public static bool IsValid(string value) => value is External or Sidecar or None;
}

public static class GatewayEndpointRoles
{
    public const string Admin = "admin";
    public const string Metrics = "metrics";
    public const string Http = "http";
    public const string Https = "https";
    public const string Tcp = "tcp";
    public const string Udp = "udp";

    public static bool IsValid(string value)
        => value is Admin or Metrics or Http or Https or Tcp or Udp;
}

public static class GatewayEndpointScopes
{
    public const string Loopback = "loopback";
    public const string Internal = "internal";
    public const string Public = "public";

    public static bool IsValid(string value) => value is Loopback or Internal or Public;
}

public static class GatewayEndpointSources
{
    public const string Declared = "declared";
    public const string Observed = "observed";
    public const string Legacy = "legacy";

    public static bool IsValid(string value) => value is Declared or Observed or Legacy;
}

/// <summary>
/// 一套 APISIX 节点对应一个实例。部署是配置与发布单位，实例是运行、健康、指标与
/// 运行时绑定单位；同一部署下可以有多个实例共享 etcd。
/// </summary>
public sealed class GatewayInstance
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>取值见 <see cref="GatewayInstanceRoles"/>；只影响 Admin 端点候选顺序。</summary>
    public string Role { get; set; } = GatewayInstanceRoles.Member;

    public bool Enabled { get; set; } = true;

    /// <summary>取值见 <see cref="GatewayAgentModes"/>。</summary>
    public string AgentMode { get; set; } = GatewayAgentModes.None;

    public Guid? HostNodeId { get; set; }

    /// <summary>绑定的代理；由 <see cref="GatewayAgent.InstanceId"/> 反向维护。</summary>
    public GatewayAgent? Agent { get; set; }

    /// <summary>运行时提供者，例如 container.podman / container.docker / host.systemd。</summary>
    public string? RuntimeProvider { get; set; }

    /// <summary>容器名、unit 名或 pod 引用。</summary>
    public string? RuntimeResourceRef { get; set; }

    public string? RuntimeConfigHash { get; set; }

    /// <summary>四层监听段起始（容器端口）；null 表示未声明。</summary>
    public int? StreamPortRangeStart { get; set; }

    /// <summary>四层监听段结束（容器端口）；null 表示未声明。</summary>
    public int? StreamPortRangeEnd { get; set; }

    /// <summary>declared / observed；声明优先，观测用于校验。</summary>
    public string? StreamPortRangeSource { get; set; }

    /// <summary>代理上报的容器端口到宿主端口映射 JSON。</summary>
    public string ObservedPortMappings { get; set; } = "[]";

    /// <summary>代理上报的其他运行时限制 JSON。</summary>
    public string RuntimeLimits { get; set; } = "{}";

    /// <summary>声明端口段与观测映射不一致时的原因码；一致时为空。</summary>
    public string? RuntimeValidationError { get; set; }

    public string? ApisixVersion { get; set; }

    public string LastHealthStatus { get; set; } = DeploymentHealthStatuses.Unknown;

    public int? LastHealthLatencyMs { get; set; }

    public string? LastHealthError { get; set; }

    public DateTimeOffset? LastHealthAt { get; set; }

    public DateTimeOffset? ObservedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public GatewayDeployment? Deployment { get; set; }

    public ServerNode? HostNode { get; set; }

    public List<GatewayEndpoint> Endpoints { get; set; } = [];
}

/// <summary>实例可达端点：Admin、指标、HTTP/HTTPS 与四层监听。</summary>
public sealed class GatewayEndpoint
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    public Guid InstanceId { get; set; }

    /// <summary>取值见 <see cref="GatewayEndpointRoles"/>。</summary>
    public string Role { get; set; } = GatewayEndpointRoles.Http;

    /// <summary>http / https / tcp / udp。</summary>
    public string Scheme { get; set; } = "http";

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; }

    /// <summary>路径前缀；Admin/Metrics 可为空或带路径。</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>取值见 <see cref="GatewayEndpointScopes"/>。</summary>
    public string Scope { get; set; } = GatewayEndpointScopes.Internal;

    /// <summary>取值见 <see cref="GatewayEndpointSources"/>。</summary>
    public string Source { get; set; } = GatewayEndpointSources.Declared;

    public bool TlsVerify { get; set; } = true;

    public Guid? CredentialId { get; set; }

    public bool Enabled { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public GatewayDeployment? Deployment { get; set; }

    public GatewayInstance? Instance { get; set; }
}
