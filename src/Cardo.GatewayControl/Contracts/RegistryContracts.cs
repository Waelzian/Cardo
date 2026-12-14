namespace Cardo.GatewayControl.Contracts;

/// <summary>注销方式：托管网关删除受管资源，外部网关只移除注册。</summary>
public static class GatewayDeregisterModes
{
    public const string Purge = "purge";
    public const string RegistryOnly = "registry_only";
}

/// <summary>注册表能力位；由类型、插件安装开关与证书推送开关计算，不单独持久化。</summary>
public sealed record GatewayCapabilities(
    bool Configure,
    bool Publish,
    bool Reconcile,
    bool PluginInstall,
    bool CertificatePush,
    bool AgentEnroll,
    string DeregisterMode);

/// <summary>网关注册表条目：注册信息、运行状态、能力与并发令牌。</summary>
public sealed record GatewayRegistryEntry(
    Guid Id,
    string Name,
    Guid? HostNodeId,
    string? HostNodeName,
    string Kind,
    string AdminUrl,
    string? DataPlaneUrl,
    string HealthStatus,
    int? HealthLatencyMs,
    DateTimeOffset? HealthCheckedAt,
    string? ApisixVersion,
    string? CardoAuthVersion,
    bool? CardoAuthPresent,
    string IdentityMode,
    Guid? TargetReleaseId,
    Guid? AppliedReleaseId,
    bool HasOpenDrift,
    int AgentCount,
    int OnlineAgentCount,
    GatewayCapabilities Capabilities,
    DateTimeOffset UpdatedAt,
    string? Version,
    Guid? SourceAppDeploymentId);

/// <summary>注册表概览计数：按类型与健康汇总，供页面摘要条使用。</summary>
public sealed record GatewayRegistrySummary(
    int Total,
    int Managed,
    int External,
    int Healthy,
    int Attention);

/// <summary>修改注册信息；只允许改类型、证书推送与声明版本，名称/URL 仍走部署更新。</summary>
public sealed record UpdateGatewayRegistryRequest(
    string Kind,
    bool? CertificatePushEnabled,
    string? CardoAuthVersion,
    string Version);
