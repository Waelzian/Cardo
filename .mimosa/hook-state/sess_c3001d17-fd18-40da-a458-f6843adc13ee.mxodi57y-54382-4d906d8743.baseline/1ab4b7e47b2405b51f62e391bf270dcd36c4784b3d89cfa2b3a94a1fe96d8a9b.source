using System.Collections.Concurrent;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Observability.Infrastructure;
using Cardo.Platform.Health;
using Cardo.Platform.Observability;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Cardo.Observability.GatewayMetrics;

/// <summary>
/// 每 60 秒抓取 managed 网关的 APISIX prometheus export server，按部署写入分钟 rollup。
/// 只解析 cardo-auth 低基数计数器；外部网关与不可达网关不阻塞其他部署。
/// 通过 PostgreSQL 会话级 advisory lock 保证多实例部署下只有一个采集者。
/// </summary>
public sealed class GatewayMetricCollector(
    IServiceScopeFactory scopeFactory,
    IHttpClientFactory httpClientFactory,
    GatewayMetricRollupStore store,
    NpgsqlDataSource dataSource,
    CardoMetrics metrics,
    BackgroundServiceHealthRegistry backgroundHealth,
    IClock clock,
    IOptions<GatewayMetricsOptions> options,
    ILogger<GatewayMetricCollector> logger) : BackgroundService
{
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

    private readonly GatewayMetricsOptions _options = options.Value;
    private readonly ConcurrentDictionary<Guid, GatewayCounters> _lastCounters = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private NpgsqlConnection? _leaderConnection;
    private DateTimeOffset _lastCleanupAt = DateTimeOffset.MinValue;

    /// <summary>采集一轮；返回 false 表示本实例不是采集者（多实例）或功能未启用。</summary>
    public async Task<bool> CollectOnceAsync(CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            return false;
        }

        // 定时器与手动 POST /collect 不能并发进入：基线的“读旧值→写新值”不是原子操作。
        await _gate.WaitAsync(cancellationToken);

        try
        {
            if (!await EnsureLeadershipAsync(cancellationToken))
            {
                return false;
            }

            List<GatewayTarget> targets;
            using (var scope = scopeFactory.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<CardoDbContext>();

                var instances = await db.GatewayInstances
                    .AsNoTracking()
                    .Where(x => x.Enabled
                                && x.DeletedAt == null
                                && x.Deployment != null
                                && x.Deployment.DeletedAt == null)
                    .Select(x => new { x.Id, x.DeploymentId, x.Name })
                    .ToListAsync(cancellationToken);

                var endpoints = await db.GatewayEndpoints
                    .AsNoTracking()
                    .Where(x => x.Role == GatewayEndpointRoles.Metrics
                                && x.Enabled
                                && x.DeletedAt == null
                                && x.Instance != null
                                && x.Instance.Enabled
                                && x.Instance.DeletedAt == null
                                && x.Instance.Deployment != null
                                && x.Instance.Deployment.DeletedAt == null)
                    .Select(x => new { x.InstanceId, x.Scheme, x.Host, x.Port, x.Path })
                    .ToListAsync(cancellationToken);

                var metricsByInstance = endpoints
                    .GroupBy(x => x.InstanceId)
                    .ToDictionary(x => x.Key, x => x.First());

                targets = instances
                    .Where(x => metricsByInstance.ContainsKey(x.Id))
                    .Select(x =>
                    {
                        var endpoint = metricsByInstance[x.Id];
                        var path = string.IsNullOrWhiteSpace(endpoint.Path)
                            ? _options.Path
                            : endpoint.Path;

                        var url = new UriBuilder(
                            endpoint.Scheme,
                            endpoint.Host,
                            endpoint.Port,
                            path.StartsWith('/') ? path : "/" + path).Uri.ToString();

                        return new GatewayTarget(x.DeploymentId, x.Id, x.Name, url);
                    })
                    .Where(x => x.MetricsUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    .ToList();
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
                        logger.LogWarning(ex, "抓取网关指标失败：{InstanceId}", target.InstanceId);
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
                    await store.CleanupAsync(_options.RetentionDays, cancellationToken);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "清理网关指标 rollup 失败。");
                }
            }

            return true;
        }
        finally
        {
            _gate.Release();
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
                backgroundHealth.Report("gateway-metrics", true);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                backgroundHealth.Report("gateway-metrics", false, ex.Message);
                logger.LogError(ex, "网关指标采集失败。");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public override void Dispose()
    {
        _gate.Dispose();
        _leaderConnection?.Dispose();
        _leaderConnection = null;
        base.Dispose();
    }

    /// <summary>
    /// 会话级 advisory lock 由专用连接持有；连接断开即释放，其他实例下一轮可接管。
    /// </summary>
    private async Task<bool> EnsureLeadershipAsync(CancellationToken cancellationToken)
    {
        if (_leaderConnection is { } existing)
        {
            try
            {
                await using var probe = new NpgsqlCommand("SELECT 1", existing);
                await probe.ExecuteScalarAsync(cancellationToken);
                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "网关指标采集领导连接失效，尝试重新获取。");
                existing.Dispose();
                _leaderConnection = null;
            }
        }

        try
        {
            var connection = await dataSource.OpenConnectionAsync(cancellationToken);
            await using var command = new NpgsqlCommand(
                "SELECT pg_try_advisory_lock(hashtext('cardo.gateway.metric_collector'))",
                connection);

            var acquired = (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);

            if (!acquired)
            {
                await connection.DisposeAsync();
                return false;
            }

            _leaderConnection = connection;
            return true;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "获取网关指标采集领导锁失败，本轮跳过。");
            return false;
        }
    }

    private async Task CollectTargetAsync(
        GatewayTarget target,
        DateTimeOffset bucketAt,
        CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(target.MetricsUrl, UriKind.Absolute, out var url)
            || url.Scheme is not ("http" or "https"))
        {
            await store.AddAsync(
                target.DeploymentId,
                target.InstanceId,
                bucketAt,
                GatewayMetricDelta.Zero,
                false,
                "invalid_metrics_url",
                cancellationToken);
            metrics.Increment(
                "cardo_gateway_metric_scrapes_total",
                "Gateway metric scrapes",
                ("result", "error"));
            return;
        }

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
                    target.DeploymentId,
                    target.InstanceId,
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

            // 空响应/HTML 错误页不能当真实计数器：否则基线被归零，下一次成功抓取
            // 会把全部累计值当成单轮增量，产生巨幅尖峰和误告警。
            if (!PrometheusGatewayParser.TryParse(body, out var counters))
            {
                await store.AddAsync(
                    target.DeploymentId,
                    target.InstanceId,
                    bucketAt,
                    GatewayMetricDelta.Zero,
                    false,
                    "invalid_body",
                    cancellationToken);
                metrics.Increment(
                    "cardo_gateway_metric_scrapes_total",
                    "Gateway metric scrapes",
                    ("result", "error"));
                return;
            }

            var hasPrevious = _lastCounters.TryGetValue(target.InstanceId, out var previous);
            var delta = hasPrevious ? ComputeDelta(previous!, counters) : GatewayMetricDelta.Zero;

            await store.AddAsync(target.DeploymentId, target.InstanceId, bucketAt, delta, true, null, cancellationToken);

            // 基线只在落库成功后推进；写入失败时保留旧基线，下一轮增量不会丢失。
            _lastCounters[target.InstanceId] = counters;
            metrics.Increment(
                "cardo_gateway_metric_scrapes_total",
                "Gateway metric scrapes",
                ("result", "ok"));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            await store.AddAsync(
                target.DeploymentId,
                target.InstanceId,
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
                target.DeploymentId,
                target.InstanceId,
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

    private static GatewayMetricDelta ComputeDelta(GatewayCounters previous, GatewayCounters current)
    {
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

    private sealed record GatewayTarget(Guid DeploymentId, Guid InstanceId, string Name, string MetricsUrl);
}
