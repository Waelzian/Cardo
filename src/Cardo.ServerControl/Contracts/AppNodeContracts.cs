using Cardo.Agent.V1;

namespace Cardo.ServerControl.Contracts;

/// <summary>
/// 节点放置所需的运行态事实。标签与 capabilities 是 JSON 文本，由 Apps 解析；
/// ServerControl 不解析应用语义。
/// </summary>
public sealed record AppNodePlacement(
    Guid Id,
    string Name,
    Guid? EnvironmentId,
    string? EnvironmentName,
    bool Online,
    bool MaintenanceMode,
    string? Os,
    string? Arch,
    int CpuCores,
    long MemoryBytes,
    bool DockerAvailable,
    string? DockerVersion,
    string? DockerApiVersion,
    string Tags,
    string Capabilities);

/// <summary>节点目录：Apps 通过它获取放置候选与单节点事实。</summary>
public interface INodeDirectory
{
    Task<IReadOnlyList<AppNodePlacement>> ListPlacementCandidatesAsync(
        IReadOnlyList<string> tags,
        Guid? environmentId,
        CancellationToken cancellationToken);

    Task<AppNodePlacement?> GetNodeAsync(Guid nodeId, CancellationToken cancellationToken);
}

/// <summary>向 Node Agent 发送应用部署消息；实现由 ServerControl 提供。</summary>
public interface INodeAgentGateway
{
    Task SendAppPlanAsync(Guid serverId, ServerMessage message, CancellationToken cancellationToken);

    Task<AgentMessage> RequestAppInspectionAsync(
        Guid serverId,
        string requestId,
        ServerMessage message,
        CancellationToken cancellationToken);
}

/// <summary>
/// Apps 实现的结果回传接口。ServerControl 只负责把消息路由进来，不引用 Apps。
/// </summary>
public interface IAppDeploymentBridge
{
    Task HandlePlanResultAsync(Guid serverId, AppPlanResult result, CancellationToken cancellationToken);

    Task HandleInspectionResultAsync(
        Guid serverId,
        AppInspectionResult result,
        CancellationToken cancellationToken);

    Task ResumeAsync(Guid serverId, CancellationToken cancellationToken);
}

/// <summary>节点删除前的跨模块保护；Apps 实现，仍有活动部署时拒绝删除。</summary>
public interface INodeDeletionGuard
{
    Task EnsureCanDeleteAsync(Guid serverId, CancellationToken cancellationToken);
}
