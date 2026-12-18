using Cardo.Certificates.Infrastructure;
using Cardo.Certificates.Services;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.Certificates.Background;

/// <summary>
/// ACME 订单恢复：把长时间无进展的活动订单重新入队；完成/失败订单保留 30 天后清理。
/// 证书中心不依赖网关部署，证书删除时订单随 FK 级联清理。
/// </summary>
public sealed class AcmeOrderRecoveryService(
    IServiceScopeFactory scopeFactory,
    IClock clock,
    ILogger<AcmeOrderRecoveryService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ScanAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "ACME 订单恢复扫描失败。");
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

    private async Task ScanAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
        var queue = scope.ServiceProvider.GetRequiredService<AcmeIssuanceQueue>();
        var now = clock.UtcNow;
        var quietBefore = now - AcmeDefaults.RecoveryQuietPeriod;

        var certificateIds = await db.CertificateOrders
            .Where(x => (x.Status == CertificateOrderStatuses.Pending
                         || x.Status == CertificateOrderStatuses.Ready
                         || x.Status == CertificateOrderStatuses.Processing
                         || x.Status == CertificateOrderStatuses.Valid)
                        && x.UpdatedAt <= quietBefore)
            .Select(x => x.CertificateId)
            .Distinct()
            .ToListAsync(cancellationToken);

        foreach (var certificateId in certificateIds)
        {
            queue.Enqueue(certificateId, renewal: true);
        }

        var runner = scope.ServiceProvider.GetRequiredService<AcmeOrderRunner>();
        var pendingCleanup = await db.CertificateOrders
            .Include(x => x.Certificate)
            .ThenInclude(x => x!.AcmeIssuer)
            .Where(x => (x.Status == CertificateOrderStatuses.Completed
                         || x.Status == CertificateOrderStatuses.Failed)
                        && x.DnsRecords != "[]"
                        && x.UpdatedAt <= quietBefore)
            .ToListAsync(cancellationToken);

        foreach (var order in pendingCleanup)
        {
            var issuer = order.Certificate?.AcmeIssuer;

            if (issuer is null)
            {
                logger.LogWarning(
                    "ACME 订单 {OrderId} 仍有待清理的 DNS 记录，但关联证书或签发配置不存在，已保留。",
                    order.Id);
                continue;
            }

            try
            {
                await runner.CleanupAsync(order, issuer, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "重试清理 ACME 订单 {OrderId} 的 DNS 记录失败。", order.Id);
            }
        }

        var expiredBefore = now.AddDays(-30);
        var removed = await db.CertificateOrders
            .Where(x => (x.Status == CertificateOrderStatuses.Completed
                         || x.Status == CertificateOrderStatuses.Failed)
                        && x.DnsRecords == "[]"
                        && x.UpdatedAt < expiredBefore)
            .ExecuteDeleteAsync(cancellationToken);

        if (removed > 0)
        {
            logger.LogInformation("清理了 {Count} 条过期 ACME 订单记录。", removed);
        }
    }
}
