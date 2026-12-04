using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Stores;

namespace Cardo.ServerControl.Services;

/// <summary>节点目录实现：放置查询只读运行态表，不暴露 EF 实体。</summary>
public sealed class NodeDirectory(NodePlacementStore store) : INodeDirectory
{
    public Task<IReadOnlyList<AppNodePlacement>> ListPlacementCandidatesAsync(
        IReadOnlyList<string> tags,
        Guid? environmentId,
        CancellationToken cancellationToken)
        => store.ListAsync(tags, environmentId, cancellationToken);

    public Task<AppNodePlacement?> GetNodeAsync(Guid nodeId, CancellationToken cancellationToken)
        => store.GetAsync(nodeId, cancellationToken);
}

/// <summary>应用部署消息通道；把 Apps 的发送/请求收敛到 ServerControl 的会话 Hub。</summary>
public sealed class NodeAgentGateway(ServerAgentSessionHub hub) : INodeAgentGateway
{
    public Task SendAppPlanAsync(
        Guid serverId,
        Cardo.Agent.V1.ServerMessage message,
        CancellationToken cancellationToken)
        => hub.SendAsync(serverId, message, cancellationToken);

    public Task<Cardo.Agent.V1.AgentMessage> RequestAppInspectionAsync(
        Guid serverId,
        string requestId,
        Cardo.Agent.V1.ServerMessage message,
        CancellationToken cancellationToken)
        => hub.RequestAsync(serverId, requestId, message, cancellationToken);
}
