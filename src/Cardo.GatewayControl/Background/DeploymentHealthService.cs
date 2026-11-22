using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Background;

/// <summary>
/// 每 30 秒用 Viewer key 探测 Admin API，记录健康状态、延迟与版本。
/// 不可达/未授权不阻止查看配置，但发布与 reconcile 的预检会阻断。
/// </summary>
public sealed class DeploymentHealthService(
    IServiceScopeFactory scopeFactory,
    IClock clock,
    ILogger<DeploymentHealthService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProbeAllAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "部署健康探测失败。");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task ProbeAllAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
        var credentials = scope.ServiceProvider.GetRequiredService<DeploymentCredentialStore>();
        var apisix = scope.ServiceProvider.GetRequiredService<ApisixAdminClient>();

        var deployments = await db.GatewayDeployments
            .Where(x => x.DeletedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var deployment in deployments)
        {
            var keys = await credentials.FindAsync(deployment.Id, cancellationToken);

            if (keys is null)
            {
                deployment.LastHealthStatus = DeploymentHealthStatuses.Unauthorized;
                deployment.LastHealthError = "凭据缺失或无法解密。";
                deployment.LastHealthAt = clock.UtcNow;
                continue;
            }

            var connection = new ApisixConnection(deployment.AdminUrl, keys.AdminKey, keys.ViewerKey);
            var probe = await apisix.ProbeViewerProbeAsync(connection, cancellationToken);

            deployment.LastHealthStatus = probe.Reachable
                ? DeploymentHealthStatuses.Healthy
                : probe.StatusCode is 401 or 403
                    ? DeploymentHealthStatuses.Unauthorized
                    : DeploymentHealthStatuses.Unreachable;
            deployment.LastHealthLatencyMs = (int)Math.Min(probe.LatencyMs, int.MaxValue);
            deployment.LastHealthError = probe.Reachable ? null : probe.Error;
            deployment.LastHealthAt = clock.UtcNow;

            if (!string.IsNullOrWhiteSpace(probe.Version))
            {
                deployment.ApisixVersion = probe.Version;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
