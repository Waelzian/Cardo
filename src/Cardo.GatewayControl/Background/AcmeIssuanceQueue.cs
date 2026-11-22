using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Background;

/// <summary>ACME 签发队列：API 只入队，后台串行执行，避免续期高峰批量下单。</summary>
public sealed class AcmeIssuanceQueue(
    IServiceScopeFactory scopeFactory,
    ILogger<AcmeIssuanceQueue> logger) : BackgroundService
{
    private readonly Channel<(Guid CertificateId, bool Renewal)> _queue =
        Channel.CreateUnbounded<(Guid, bool)>();

    public void Enqueue(Guid certificateId, bool renewal = false)
        => _queue.Writer.TryWrite((certificateId, renewal));

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var (certificateId, renewal) = await _queue.Reader.ReadAsync(stoppingToken);

                using var scope = scopeFactory.CreateScope();
                var acme = scope.ServiceProvider.GetRequiredService<Services.AcmeCertificateService>();
                await acme.IssueAsync(certificateId, renewal, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "ACME 签发任务失败，等待下一次入队。");
            }
        }
    }

    private async Task RecoverAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Cardo.Data.CardoDbContext>();
        var ids = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
            .ToListAsync(
                db.GatewayCertificates
                    .Where(x => x.Source == Cardo.Data.Entities.CertificateSources.Acme
                                && (x.Status == Cardo.Data.Entities.CertificateStatuses.Pending
                                    || (x.Status == Cardo.Data.Entities.CertificateStatuses.Issuing
                                        && (x.LastAttemptAt == null
                                            || x.LastAttemptAt < DateTimeOffset.UtcNow.AddMinutes(-15)))))
                    .Select(x => x.Id),
                cancellationToken);

        foreach (var id in ids)
        {
            Enqueue(id, renewal: true);
        }
    }
}
