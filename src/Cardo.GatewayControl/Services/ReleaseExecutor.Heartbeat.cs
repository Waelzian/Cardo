using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Security;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

public sealed partial class ReleaseExecutor
{
    private async Task HeartbeatAsync(
        Guid releaseId,
        Guid deploymentId,
        string executorId,
        ReleaseControl control,
        CancellationToken cancellationToken)
    {
        var failures = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var heartbeatDb = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
                var heartbeatLeases = scope.ServiceProvider.GetRequiredService<ClusterLeaseStore>();

                var renewed = await heartbeatLeases.RenewAsync(deploymentId, executorId, cancellationToken);

                if (!renewed)
                {
                    control.MarkLeaseLost();
                    logger.LogWarning("发布 {ReleaseId} 的部署租约已丢失，执行将中止。", releaseId);
                    return;
                }

                var cancelRequested = await heartbeatDb.GatewayReleases
                    .Where(x => x.Id == releaseId && x.Status == ReleaseStatuses.Applying)
                    .Select(x => x.CancelRequestedAt != null)
                    .FirstOrDefaultAsync(cancellationToken);

                if (cancelRequested)
                {
                    control.RequestCancel();
                }

                await heartbeatDb.GatewayReleases
                    .Where(x => x.Id == releaseId
                                && x.Status == ReleaseStatuses.Applying
                                && x.ExecutorId == executorId)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(x => x.HeartbeatAt, clock.UtcNow),
                        cancellationToken);

                failures = 0;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // 一次瞬时数据库错误不能让心跳永久退出：租约过期后其他实例会接管，
                // 本执行器若继续写 APISIX 就会双写。累计失败超过租约窗口即主动放弃。
                failures++;
                logger.LogWarning(
                    ex,
                    "发布 {ReleaseId} 心跳更新失败（连续 {Failures} 次）。",
                    releaseId,
                    failures);

                if (failures >= 4)
                {
                    control.MarkLeaseLost();
                    logger.LogError("发布 {ReleaseId} 心跳连续失败，租约可能已过期，停止执行。", releaseId);
                    return;
                }
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(15), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
