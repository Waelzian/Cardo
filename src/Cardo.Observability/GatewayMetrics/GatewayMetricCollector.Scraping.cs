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

public sealed partial class GatewayMetricCollector
{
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
            if (!PrometheusGatewayParser.TryParseSnapshot(body, out var snapshot))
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

            await observerWriter.WriteAsync(
                target.DeploymentId,
                target.InstanceId,
                clock.UtcNow,
                snapshot,
                cancellationToken);

            var counters = snapshot.Counters;
            var hasPrevious = _lastCounters.TryGetValue(target.InstanceId, out var previous);
            var delta = snapshot.HasAuthMetrics && hasPrevious
                ? ComputeDelta(previous!, counters)
                : GatewayMetricDelta.Zero;

            await store.AddAsync(target.DeploymentId, target.InstanceId, bucketAt, delta, true, null, cancellationToken);

            // 基线只在落库成功后推进；写入失败时保留旧基线，下一轮增量不会丢失。
            if (snapshot.HasAuthMetrics)
            {
                _lastCounters[target.InstanceId] = counters;
            }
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
