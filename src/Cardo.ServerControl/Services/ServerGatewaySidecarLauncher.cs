using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Logging;

namespace Cardo.ServerControl.Services;

/// <summary>通过在线 Server Agent 的 ContainerOps 通道拉起或清理网关 sidecar 容器。</summary>
public sealed class ServerGatewaySidecarLauncher(
    ServerContainerWorkspaceService containers,
    ILogger<ServerGatewaySidecarLauncher> logger) : IGatewaySidecarLauncher
{
    public async Task<GatewaySidecarLaunchResult> EnsureSidecarAsync(
        Guid nodeId,
        GatewaySidecarSpec spec,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await containers.ExecuteOperationAsync(
                nodeId,
                "gateway.sidecar.ensure",
                spec.ContainerName,
                spec,
                cancellationToken);

            var message = string.IsNullOrWhiteSpace(result.Message)
                ? "已下发 sidecar 启动任务。"
                : result.Message;
            return new GatewaySidecarLaunchResult(true, message);
        }
        catch (BusinessErrorException ex)
        {
            logger.LogWarning(
                "向节点 {NodeId} 下发网关 sidecar {Container} 失败：{Code} - {Message}",
                nodeId,
                spec.ContainerName,
                ex.Code,
                ex.Message);
            return new GatewaySidecarLaunchResult(false, ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(
                ex,
                "向节点 {NodeId} 下发网关 sidecar {Container} 异常。",
                nodeId,
                spec.ContainerName);
            return new GatewaySidecarLaunchResult(false, ex.Message);
        }
    }

    public async Task RemoveSidecarAsync(
        Guid nodeId,
        string containerName,
        bool removeVolume,
        CancellationToken cancellationToken)
    {
        try
        {
            await containers.ExecuteOperationAsync(
                nodeId,
                "gateway.sidecar.remove",
                containerName,
                new { removeVolume },
                cancellationToken);
        }
        catch (BusinessErrorException ex)
        {
            logger.LogWarning(
                "清理节点 {NodeId} 网关 sidecar {Container} 失败：{Code} - {Message}",
                nodeId,
                containerName,
                ex.Code,
                ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(
                ex,
                "清理节点 {NodeId} 网关 sidecar {Container} 异常。",
                nodeId,
                containerName);
        }
    }
}
