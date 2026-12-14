using Cardo.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 应用部署状态变化后触发网关注册全量同步。同步本身幂等，
/// 使用独立作用域避免与调用方的 DbContext 共享跟踪状态。
/// </summary>
public sealed class AppDeploymentGatewayObserver(
    IServiceScopeFactory scopeFactory,
    ILogger<AppDeploymentGatewayObserver> logger) : IAppDeploymentLifecycleObserver
{
    public async Task OnDeploymentChangedAsync(
        Guid appDeploymentId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var registration = scope.ServiceProvider.GetRequiredService<GatewayAppRegistrationService>();
            await registration.SyncAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 调用方取消不视为同步失败。
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "应用部署 {DeploymentId} 变化后同步网关登记失败。", appDeploymentId);
        }
    }
}