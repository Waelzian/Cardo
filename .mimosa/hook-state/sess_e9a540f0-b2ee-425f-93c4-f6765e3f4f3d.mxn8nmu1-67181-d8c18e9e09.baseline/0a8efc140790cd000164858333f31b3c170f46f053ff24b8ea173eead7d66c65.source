using Cardo.Certificates.Abstractions;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Services;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Background;

/// <summary>
/// ACME 证书绑定推送重试：证书已签发但系统发布未收敛时，每 2 分钟重试；
/// 只重新生成证书系统发布，不重新向 CA 下单。手工证书仍由正常发布推进。
/// </summary>
public sealed class CertificateBindingSyncRetryService(
    IServiceScopeFactory scopeFactory,
    ILogger<CertificateBindingSyncRetryService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RetryAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "证书绑定系统发布重试失败。");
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

    private async Task RetryAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
        var certificates = scope.ServiceProvider.GetRequiredService<ICertificateQuery>();
        var push = scope.ServiceProvider.GetRequiredService<GatewayCertificatePushService>();
        var audit = scope.ServiceProvider.GetRequiredService<AuditEventWriter>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();

        var bindings = await db.GatewayCertificateBindings
            .Include(x => x.Deployment)
            .Where(x => (x.Status == CertificateBindingStatuses.Failed
                         || x.Status == CertificateBindingStatuses.Blocked)
                        && x.Deployment != null
                        && x.Deployment.DeletedAt == null)
            .ToListAsync(cancellationToken);

        if (bindings.Count == 0)
        {
            return;
        }

        var descriptors = await certificates.FindManyAsync(
            bindings.Select(x => x.CertificateId).Distinct().ToList(),
            cancellationToken);

        foreach (var binding in bindings)
        {
            if (!descriptors.TryGetValue(binding.CertificateId, out var certificate)
                || certificate.Source != CertificateSources.Acme)
            {
                continue;
            }

            var now = clock.UtcNow;

            if (binding.Deployment!.CertificatePushEnabled is false)
            {
                binding.Status = CertificateBindingStatuses.Blocked;
                binding.LastError = "该网关未开启证书推送；ACME 材料不会自动下发。";
                binding.UpdatedAt = now;
                await db.SaveChangesAsync(cancellationToken);
                continue;
            }

            if (certificate.Status is not (CertificateStatuses.Issued or CertificateStatuses.Expiring))
            {
                continue;
            }

            try
            {
                await push.PushAsync(binding.Id, cancellationToken);

                await audit.WriteAsync(
                    "gateway.certificate_binding.sync_retried",
                    null,
                    "system",
                    "gateway_certificate_binding",
                    binding.Id.ToString(),
                    null,
                    null,
                    cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                binding.Status = CertificateBindingStatuses.Failed;
                binding.LastError = ex.Message.Length <= 1000 ? ex.Message : ex.Message[..1000];
                binding.UpdatedAt = clock.UtcNow;
                await db.SaveChangesAsync(cancellationToken);

                logger.LogWarning(
                    ex,
                    "证书绑定 {BindingId} 系统发布重试仍失败。",
                    binding.Id);
            }
        }
    }
}
