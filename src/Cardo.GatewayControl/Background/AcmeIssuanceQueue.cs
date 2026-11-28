using System.Collections.Concurrent;
using System.Threading.Channels;
using Cardo.GatewayControl.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Background;

/// <summary>ACME 签发队列：API 只入队，后台串行执行，避免续期高峰批量下单。</summary>
public sealed class AcmeIssuanceQueue(
    IServiceScopeFactory scopeFactory,
    Cardo.Shared.Abstractions.IClock clock,
    ILogger<AcmeIssuanceQueue> logger) : BackgroundService
{
    private readonly Channel<(Guid CertificateId, bool Renewal)> _queue =
        Channel.CreateUnbounded<(Guid, bool)>();

    private readonly ConcurrentDictionary<Guid, byte> _queued = new();
    private readonly ConcurrentDictionary<Guid, byte> _inFlight = new();

    public void Enqueue(Guid certificateId, bool renewal = false)
    {
        if (_queued.ContainsKey(certificateId) || _inFlight.ContainsKey(certificateId))
        {
            return;
        }

        TryEnqueue(certificateId, renewal);
    }

    /// <summary>
    /// 允许当前正在签发的证书预约下一次执行；用于订单失败后的立即重下单。
    /// 队列只有一个消费者，预约项会在当前任务结束后被读取。
    /// </summary>
    public void EnqueueAfterCurrent(Guid certificateId, bool renewal = false)
    {
        if (_queued.ContainsKey(certificateId))
        {
            return;
        }

        TryEnqueue(certificateId, renewal);
    }

    private void TryEnqueue(Guid certificateId, bool renewal)
    {
        if (!_queued.TryAdd(certificateId, 0))
        {
            return;
        }

        if (!_queue.Writer.TryWrite((certificateId, renewal)))
        {
            _queued.TryRemove(certificateId, out _);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var (certificateId, renewal) = await _queue.Reader.ReadAsync(stoppingToken);

                if (!_inFlight.TryAdd(certificateId, 0))
                {
                    _queued.TryRemove(certificateId, out _);
                    continue;
                }

                _queued.TryRemove(certificateId, out _);

                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var acme = scope.ServiceProvider.GetRequiredService<Services.AcmeCertificateService>();
                    await acme.IssueAsync(certificateId, renewal, stoppingToken);
                }
                finally
                {
                    _inFlight.TryRemove(certificateId, out _);
                }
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
                                && x.Deployment != null
                                && x.Deployment.DeletedAt == null
                                && (x.Status == Cardo.Data.Entities.CertificateStatuses.Pending
                                    || (x.Status == Cardo.Data.Entities.CertificateStatuses.Issuing
                                        && (x.LastAttemptAt == null
                                            || x.LastAttemptAt < clock.UtcNow - AcmeDefaults.StaleAfter))
                                    || db.CertificateOrders.Any(o => o.CertificateId == x.Id
                                        && (o.Status == Cardo.Data.Entities.CertificateOrderStatuses.Pending
                                            || o.Status == Cardo.Data.Entities.CertificateOrderStatuses.Ready
                                            || o.Status == Cardo.Data.Entities.CertificateOrderStatuses.Processing
                                            || o.Status == Cardo.Data.Entities.CertificateOrderStatuses.Valid))))
                    .Select(x => x.Id),
                cancellationToken);

        foreach (var id in ids)
        {
            Enqueue(id, renewal: true);
        }
    }
}
