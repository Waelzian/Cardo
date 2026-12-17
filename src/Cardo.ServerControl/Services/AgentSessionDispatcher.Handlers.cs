using Cardo.Agent.V1;
using Cardo.ServerControl.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cardo.ServerControl.Services;

public sealed partial class AgentSessionDispatcher
{
    private async Task OnInventoryAsync(
        AgentConnection connection,
        AgentMessage message,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var inventory = scope.ServiceProvider.GetRequiredService<ServerInventoryService>();
            await inventory.SaveAsync(connection.ServerId, message.Inventory, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "写入服务器 {ServerId} 库存快照失败。", connection.ServerId);
            var existing = message.Inventory.Error;
            message.Inventory.Error = string.IsNullOrWhiteSpace(existing)
                ? "库存快照保存失败"
                : $"{existing}; 库存快照保存失败";
        }

        if (!string.IsNullOrWhiteSpace(message.Inventory.RequestId))
        {
            connection.CompletePending(message.Inventory.RequestId, message);
        }
    }

    private async Task OnUpdateResultAsync(
        Guid serverId,
        AgentUpdateResult result,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var updates = scope.ServiceProvider.GetRequiredService<AgentUpdateService>();
            await updates.HandleResultAsync(
                serverId,
                result.ReleaseId,
                result.Success,
                result.Error,
                cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "回写服务器 {ServerId} 的 Agent 更新结果失败。", serverId);
        }
    }

    private async Task HandleCommandResultAsync(
        Guid serverId,
        CommandResult result,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var commands = scope.ServiceProvider.GetRequiredService<ServerCommandService>();
                await commands.HandleResultAsync(serverId, result, cancellationToken);
                return;
            }
            catch (Exception ex) when (attempt < 3 && ex is not OperationCanceledException)
            {
                logger.LogWarning(
                    ex,
                    "回写命令 {CommandId} 结果失败（第 {Attempt} 次），准备重试。",
                    result.CommandId,
                    attempt);
                await Task.Delay(200, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "回写命令 {CommandId} 结果失败。", result.CommandId);
                return;
            }
        }
    }

    private async Task OnAppPlanResultAsync(
        Guid serverId,
        AppPlanResult result,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<IAppDeploymentBridge>() is { } bridge)
            {
                await bridge.HandlePlanResultAsync(serverId, result, cancellationToken);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "回写应用部署操作 {OperationId} 结果失败。", result.OperationId);
        }
    }

    private async Task OnAppInspectionResultAsync(
        Guid serverId,
        AppInspectionResult result,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<IAppDeploymentBridge>() is { } bridge)
            {
                await bridge.HandleInspectionResultAsync(serverId, result, cancellationToken);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "回写应用部署 {DeploymentId} 检查结果失败。", result.DeploymentId);
        }
    }
}
