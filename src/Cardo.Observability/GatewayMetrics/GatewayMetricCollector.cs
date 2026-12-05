using System.Collections.Concurrent;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Observability.Infrastructure;
using Cardo.Platform.Observability;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.GatewayMetrics;

/// <summary>
/// 每 60 秒抓取 managed 网关的 APISIX prometheus export server，按部署写入分钟 rollup。
/// 只解析 cardo-auth 低基数计数器；外部网关与不可达网关不阻塞其他部署。
/// </summary>
public sealed class GatewayMetricCollector(
    IServiceScopeFactory scopeFactory,
    IHttpClientFactory httpClientFactory,
    GatewayMetricRollupStore store,
    CardoMetrics metrics,
    IClock clock,
    IOptions<GatewayMetricsOptions> options,
    ILogger<GatewayMetricCollector> logger) : BackgroundService
{
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

    private readonly GatewayMetricsOptions _options = options.Value;
    private readonly ConcurrentDictionary<Guid, GatewayCounters> _lastCounters = new();
    private DateTimeOffset _lastCleanupAt = DateTimeOffset.MinValue;

    public async Task CollectOnceAsync(CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            return;
        }

        List<GatewayTarget> targets;
        using (var scope = scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();
            targets = await db.GatewayDeployments
                .AsNoTracking()
                .Where(x => x.DeletedAt == null && x.Kind == GatewayKinds.Managed)
                .Select(x => new GatewayTarget(x.Id, x.Name, x.AdminUrl))
                .ToListAsync(cancellationToken);
        }

        var bucketAt = TruncateToMinute(clock.UtcNow);

        await Parallel.ForEachAsync(
            targets,
            new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancellationToken },
            async (target, token) =>
            {
                try
                {
                    await CollectTargetAsync(target, bucketAt, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "抓取网关指标失败：{DeploymentId}", target.Id);
                    metrics.Increment(
                        "cardo_gateway_metric_scrapes_total",
                        "Gateway metric scrapes",
                        ("result", "error"));
                }
            });

        if (clock.UtcNow - _lastCleanupAt >= CleanupInterval)
        {
            _lastCleanupAt = clock.UtcNow;

            try
            {
                await store.CleanupAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "清理网关指标 rollup 失败。");
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(10, _options.IntervalSeconds)));

        do
        {
            try
            {
                await CollectOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "网关指标采集失败。");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task CollectTargetAsync(
        GatewayTarget target,
        DateTimeOffset bucketAt,
        CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(target.AdminUrl, UriKind.Absolute, out var admin))
        {
            await store.AddAsync(
                target.Id,
                bucketAt,
                GatewayMetricDelta.Zero,
                false,
                "invalid_admin_url",
                cancellationToken);
            metrics.Increment(
                "cardo_gateway_metric_scrapes_total",
                "Gateway metric scrapes",
                ("result", "error"));
            return;
        }

        var url = new UriBuilder("http", admin.Host, _options.Port, _options.Path).Uri;
        var client = httpClientFactory.CreateClient("observability-gateway-metrics");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(_options.TimeoutMs));

        try
        {
            using var response = await client.GetAsync(url, timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                await store.AddAsync(
                    target.Id,
                    bucketAt,
                    GatewayMetricDelta.Zero,
                    false,
                    $"http_{ (int)response.StatusCode }",
                    cancellationToken);
                metrics.Increment(
                    "cardo_gateway_metric_scrapes_total",
                    "Gateway metric scrapes",
                    ("result", "error"));
                return;
            }

            var counters = PrometheusGatewayParser.Parse(body);
            var delta = ComputeDelta(target.Id, counters);

            await store.AddAsync(target.Id, bucketAt, delta, true, null, cancellationToken);
            metrics.Increment(
                "cardo_gateway_metric_scrapes_total",
                "Gateway metric scrapes",
                ("result", "ok"));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            await store.AddAsync(
                target.Id,
                bucketAt,
                GatewayMetricDelta.Zero,
                false,
                "timeout",
                cancellationToken);
            metrics.Increment(
                "cardo_gateway_metric_scrapes_total",
                "Gateway metric scrapes",
                ("result", "error"));
        }
        catch (HttpRequestException)
        {
            await store.AddAsync(
                target.Id,
                bucketAt,
                GatewayMetricDelta.Zero,
                false,
                "unreachable",
                cancellationToken);
            metrics.Increment(
                "cardo_gateway_metric_scrapes_total",
                "Gateway metric scrapes",
                ("result", "error"));
        }
    }

    private GatewayMetricDelta ComputeDelta(Guid deploymentId, GatewayCounters current)
    {
        if (!_lastCounters.TryGetValue(deploymentId, out var previous))
        {
            _lastCounters[deploymentId] = current;
            return GatewayMetricDelta.Zero;
        }

        _lastCounters[deploymentId] = current;

        var reasons = new Dictionary<string, long>(StringComparer.Ordinal);

        foreach (var (reason, value) in current.Reasons)
        {
            var delta = Delta(value, previous.Reasons.GetValueOrDefault(reason));
            if (delta > 0)
            {
                reasons[reason] = (long)delta;
            }
        }

        return new GatewayMetricDelta(
            (long)Delta(current.Requests, previous.Requests),
            (long)Delta(current.Allowed, previous.Allowed),
            (long)Delta(current.Denied, previous.Denied),
            (long)Delta(
                current.Reasons.GetValueOrDefault("redis_unavailable"),
                previous.Reasons.GetValueOrDefault("redis_unavailable")),
            (long)Delta(
                current.Reasons.GetValueOrDefault("idp_unavailable"),
                previous.Reasons.GetValueOrDefault("idp_unavailable")),
            (long)Delta(current.RefreshOk, previous.RefreshOk),
            (long)Delta(current.RefreshFail, previous.RefreshFail),
            (long)Delta(current.RefreshLocked, previous.RefreshLocked),
            (long)Delta(current.BreakerOpen, previous.BreakerOpen),
            (long)Delta(current.MappingWriteFailed, previous.MappingWriteFailed),
            reasons);
    }

    private static double Delta(double current, double previous)
        => current >= previous ? current - previous : current;

    private static DateTimeOffset TruncateToMinute(DateTimeOffset value)
        => new(
            value.Year,
            value.Month,
            value.Day,
            value.Hour,
            value.Minute,
            0,
            TimeSpan.Zero);

    private sealed record GatewayTarget(Guid Id, string Name, string AdminUrl);
}
