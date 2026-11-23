using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Models;
using Cardo.GatewayControl.Security;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Background;

/// <summary>
/// 证书系统发布重试：证书已签发但未进入数据面（sync_failed）时，每 2 分钟重试
/// 生成仅证书系统发布；不重新向 CA 下单。
/// </summary>
public sealed class CertificateSyncRetryService(
    IServiceScopeFactory scopeFactory,
    ILogger<CertificateSyncRetryService> logger) : BackgroundService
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
                logger.LogError(ex, "证书系统发布重试失败。");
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
        var protector = scope.ServiceProvider.GetRequiredService<GatewaySecretProtector>();
        var releases = scope.ServiceProvider.GetRequiredService<Services.CertificateSyncReleaseService>();
        var audit = scope.ServiceProvider.GetRequiredService<AuditEventWriter>();

        var certificates = await db.GatewayCertificates
            .Where(x => x.Source == CertificateSources.Acme
                        && x.Status == CertificateStatuses.SyncFailed
                        && x.Pairs != "[]"
                        && x.Deployment != null
                        && x.Deployment.DeletedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var certificate in certificates)
        {
            var material = CertificateMaterialJson.Parse(certificate.Pairs).FirstOrDefault();

            if (material is null)
            {
                continue;
            }

            try
            {
                var keyPem = protector.UnprotectCertificateKey(material.KeyCiphertext);
                await releases.CreateAsync(certificate, keyPem, cancellationToken);
                certificate.Status = CertificateStatuses.Issued;
                certificate.LastError = null;
                certificate.UpdatedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(cancellationToken);

                await audit.WriteAsync(
                    "gateway.certificate.sync_retried",
                    null,
                    "acme",
                    "gateway_certificate",
                    certificate.Id.ToString(),
                    null,
                    null,
                    cancellationToken);
            }
            catch (Exception ex) when (ex is BusinessErrorException
                                           or System.Security.Cryptography.CryptographicException)
            {
                logger.LogWarning(ex, "证书 {CertificateId} 系统发布重试仍失败。", certificate.Id);
                continue;
            }
        }
    }
}
