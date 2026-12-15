namespace Cardo.Shared;

/// <summary>应用部署中的网关端口映射。</summary>
public sealed record AppGatewayPort(
    string ContainerName,
    string PortName,
    int ContainerPort,
    int HostPort,
    string Protocol);

/// <summary>应用包声明的网关注册规则。</summary>
public sealed record AppGatewayDefinition(
    string AdminPortName,
    string DataPlanePortName,
    string AdminKeyParameter,
    string ViewerKeyParameter,
    string? RegionLabelParameter,
    string? LongitudeParameter,
    string? LatitudeParameter,
    string? MetricsPortName,
    string RuntimeKind,
    string RuntimeResourceName,
    string AgentMode);

/// <summary>
/// 已应用网关应用的运行态快照。Secrets 仅在受信模块内存中使用，不得写日志或持久化。
/// </summary>
public sealed record AppGatewayRuntime(
    Guid AppDeploymentId,
    string DeploymentName,
    string PackageSlug,
    string PackageVersion,
    Guid NodeId,
    string NodeName,
    string NodeAddress,
    string Status,
    string Health,
    AppGatewayDefinition Gateway,
    IReadOnlyList<AppGatewayPort> Ports,
    IReadOnlyDictionary<string, string> Config,
    IReadOnlyDictionary<string, string> Secrets,
    DateTimeOffset UpdatedAt);

/// <summary>由 Apps 模块实现，向 Gateway 提供可自动注册的网关应用。</summary>
public interface IAppGatewayDeploymentSource
{
    Task<IReadOnlyList<AppGatewayRuntime>> ListGatewayDeploymentsAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// 应用部署状态变化观察者。实现方必须自行保证幂等；异常只记录，不阻断应用操作。
/// </summary>
public interface IAppDeploymentLifecycleObserver
{
    Task OnDeploymentChangedAsync(Guid appDeploymentId, CancellationToken cancellationToken = default);
}