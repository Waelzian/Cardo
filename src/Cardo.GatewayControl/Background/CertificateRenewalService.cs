using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Background;

/// <summary>
/// 证书续期扫描：每 10 分钟检查自动续期的 ACME 证书；
/// 失败按 1/5/15/30 分钟退避，单证书串行由签发队列与门闩保证。
/// </summary>
public sealed class CertificateRenewalService(
    IServiceScopeFactory scopeFactory,
    IClock clock,
    ILogger<CertificateRenewalService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);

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
                logger.LogError(ex, "证书续期扫描失败。");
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
        var acme = scope.ServiceProvider.GetRequiredService<Services.AcmeCertificateService>();
        var now = clock.UtcNow;

        var stale = await db.GatewayCertificates
            .Where(x => x.Status == CertificateStatuses.Issuing
                        && (x.LastAttemptAt == null
                            || x.LastAttemptAt < now - AcmeDefaults.StaleAfter)
                        && x.Deployment != null
                        && x.Deployment.DeletedAt == null
                        && !db.CertificateOrders.Any(o => o.CertificateId == x.Id
                            && (o.Status == CertificateOrderStatuses.Pending
                                || o.Status == CertificateOrderStatuses.Ready
                                || o.Status == CertificateOrderStatuses.Processing
                                || o.Status == CertificateOrderStatuses.Valid)))
            .ToListAsync(cancellationToken);

        foreach (var certificate in stale)
        {
            certificate.Status = CertificateStatuses.Failed;
            certificate.LastError = "签发任务中断；已排队重试。";
            certificate.UpdatedAt = now;
            queue.Enqueue(certificate.Id, renewal: true);
        }

        var candidates = await db.GatewayCertificates
            .Include(x => x.AcmeIssuer)
            .Where(x => x.Source == CertificateSources.Acme
                        && x.AutoRenew
                        && x.AcmeIssuer != null
                        && x.AcmeIssuer.Enabled
                        && x.ExpiresAt != null
                        && x.Status != CertificateStatuses.Issuing
                        && x.SystemManaged
                        && x.Deployment != null
                        && x.Deployment.DeletedAt == null
                        && x.Deployment.CertificatePushEnabled
                        && !db.CertificateOrders.Any(o => o.CertificateId == x.Id
                            && (o.Status == CertificateOrderStatuses.Pending
                                || o.Status == CertificateOrderStatuses.Ready
                                || o.Status == CertificateOrderStatuses.Processing
                                || o.Status == CertificateOrderStatuses.Valid)))
            .ToListAsync(cancellationToken);

        foreach (var certificate in candidates)
        {
            var ariStart = await acme.GetAriRenewalStartAsync(certificate.Id, cancellationToken);
            var due = ariStart is { } suggested
                ? now >= suggested
                : certificate.ExpiresAt <= now.AddDays(certificate.AcmeIssuer!.RenewalLeadDays);

            if (!due)
            {
                continue;
            }

            if (!BackoffElapsed(certificate, now))
            {
                continue;
            }

            queue.Enqueue(certificate.Id, renewal: true);

            logger.LogInformation(
                "证书 {CertificateId} 进入续期队列（到期 {ExpiresAt}）。",
                certificate.Id,
                certificate.ExpiresAt);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static bool BackoffElapsed(GatewayCertificate certificate, DateTimeOffset now)
    {
        if (certificate.RenewalFailures <= 0 || certificate.LastAttemptAt is null)
        {
            return true;
        }

        var minutes = certificate.RenewalFailures switch
        {
            1 => 1,
            2 => 5,
            3 => 15,
            _ => 30,
        };

        return certificate.LastAttemptAt.Value.AddMinutes(minutes) <= now;
    }
}
