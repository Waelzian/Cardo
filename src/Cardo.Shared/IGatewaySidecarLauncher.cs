namespace Cardo.Shared;

public sealed record GatewaySidecarSpec(
    string ContainerName,
    string Image,
    string PanelUrl,
    string EnrollToken,
    string AgentName,
    string RuntimeKind,
    string TargetContainer,
    string? StreamPortRange,
    string? ServerCertSha256,
    Guid InstanceId);

public sealed record GatewaySidecarLaunchResult(bool Success, string Message);

/// <summary>
/// 网关控制面通过此接口请求节点侧 Server Agent 拉起或清理托管 APISIX 的 sidecar 代理容器，
/// 避免 GatewayControl 直接依赖 ServerControl。
/// </summary>
public interface IGatewaySidecarLauncher
{
    Task<GatewaySidecarLaunchResult> EnsureSidecarAsync(
        Guid nodeId,
        GatewaySidecarSpec spec,
        CancellationToken cancellationToken);

    Task RemoveSidecarAsync(
        Guid nodeId,
        string containerName,
        bool removeVolume,
        CancellationToken cancellationToken);
}
