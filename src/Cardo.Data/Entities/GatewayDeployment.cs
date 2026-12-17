namespace Cardo.Data.Entities;

public static class GatewayIdentityModes
{
    public const string Cardo = "cardo";
    public const string Native = "native";
    public const string Hybrid = "hybrid";

    public static bool IsValid(string value) => value is Cardo or Native or Hybrid;

    public static bool UsesCardo(string value) => value is Cardo or Hybrid;

    public static bool AllowsNative(string value) => value is Native or Hybrid;
}

public static class GatewayKinds
{
    public const string Managed = "managed";
    public const string External = "external";

    public static bool IsValid(string value) => value is Managed or External;
}

public static class DeploymentHealthStatuses
{
    public const string Unknown = "unknown";
    public const string Healthy = "healthy";
    public const string Degraded = "degraded";
    public const string Unreachable = "unreachable";
    public const string Unauthorized = "unauthorized";

    public static bool IsValid(string value)
        => value is Unknown or Healthy or Degraded or Unreachable or Unauthorized;
}

/// <summary>
/// 一套 APISIX + etcd 对应一个网关部署。部署是配置与发布单位：
/// 业务应用、路由、上游、目标、快照与发布都属于部署。
/// </summary>
public sealed class GatewayDeployment
{
    public Guid Id { get; set; }

    /// <summary>网关实例所在宿主节点；为空表示外部/未登记节点。</summary>
    public Guid? HostNodeId { get; set; }

    /// <summary>来源应用部署；应用商店网关应用自动注册时写入，手工部署为空。</summary>
    public Guid? SourceAppDeploymentId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>取值见 <see cref="GatewayKinds"/>；托管网关由 Cardo 负责插件、证书与注销清理。</summary>
    public string Kind { get; set; } = GatewayKinds.Managed;

    /// <summary>是否允许证书中心推送 ACME/续期系统证书；手工证书与普通发布不受影响。</summary>
    public bool CertificatePushEnabled { get; set; } = true;

    /// <summary>声明的 cardo-auth 插件版本；不是运行时观测值。</summary>
    public string? CardoAuthVersion { get; set; }

    /// <summary>APISIX Admin API 基址，仅 http/https；未删除部署间唯一。</summary>
    public string AdminUrl { get; set; } = string.Empty;

    /// <summary>业务访问地址（例如 https://api.example.com），仅用于界面展示与 L4 端口探测。</summary>
    public string? DataPlaneUrl { get; set; }

    /// <summary>实时大屏展示的区域标签；为空时使用平台默认中心点。</summary>
    public string? RegionLabel { get; set; }

    /// <summary>大屏飞线落点经度；与 <see cref="Latitude"/> 同时为空或同时有值。</summary>
    public double? Longitude { get; set; }

    /// <summary>大屏飞线落点纬度；与 <see cref="Longitude"/> 同时为空或同时有值。</summary>
    public double? Latitude { get; set; }

    public string? ApisixVersion { get; set; }

    /// <summary>已启用插件清单的 hash，用于发布预检与升级提示。</summary>
    public string? PluginInventoryHash { get; set; }

    /// <summary>插件 schema 目录的 hash；探测时刷新。</summary>
    public string? PluginCatalogHash { get; set; }

    public DateTimeOffset? PluginCatalogUpdatedAt { get; set; }

    /// <summary>stream 模式探测结果；null 表示未探测。</summary>
    public bool? StreamSupported { get; set; }

    /// <summary>不含密钥的 stream 探测错误摘要。</summary>
    public string? StreamProbeError { get; set; }

    public DateTimeOffset? StreamProbedAt { get; set; }

    /// <summary>取值见 <see cref="DeploymentHealthStatuses"/>。</summary>
    public string LastHealthStatus { get; set; } = DeploymentHealthStatuses.Unknown;

    public int? LastHealthLatencyMs { get; set; }

    /// <summary>不含密钥的健康检查错误摘要。</summary>
    public string? LastHealthError { get; set; }

    public DateTimeOffset? LastHealthAt { get; set; }

    /// <summary>最近一次健康状态发生变化的时间；用于“持续不健康”判定。</summary>
    public DateTimeOffset? LastHealthChangedAt { get; set; }

    /// <summary>应运行的发布；漂移期望值来源。</summary>
    /// <summary>取值见 <see cref="GatewayIdentityModes"/>；默认由 Cardo 身份链路保护。</summary>
    public string IdentityMode { get; set; } = GatewayIdentityModes.Cardo;

    /// <summary>是否允许配置会在数据面执行代码的不安全插件；开启需双人审批。</summary>
    public bool UnsafePluginsEnabled { get; set; }

    /// <summary>是否允许通过代理安装插件包；默认关闭，开启需 MFA。</summary>
    public bool PluginInstallationsEnabled { get; set; }

    /// <summary>是否允许原生字段补丁与原生 service/plugin_config/proto；默认关闭。</summary>
    public bool NativeResourcesEnabled { get; set; }

    public Guid? TargetReleaseId { get; set; }

    /// <summary>最近一次完全收敛的发布。</summary>
    public Guid? AppliedReleaseId { get; set; }

    public int SortOrder { get; set; }

    /// <summary>检测到漂移后是否自动按目标发布收敛；仅 managed 生效，默认关闭。</summary>
    public bool AutoReconcileEnabled { get; set; }

    /// <summary>两次自动收敛之间的最小间隔，避免失败时形成循环；范围 1–1440 分钟。</summary>
    public int AutoReconcileCooldownMinutes { get; set; } = 10;

    public DateTimeOffset? LastAutoReconcileAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>宿主节点导航；节点删除仅置空 <see cref="HostNodeId"/>。</summary>
    public ServerNode? HostNode { get; set; }

    public List<GatewayInstance> Instances { get; set; } = [];

    public DeploymentCredential? Credential { get; set; }
}
