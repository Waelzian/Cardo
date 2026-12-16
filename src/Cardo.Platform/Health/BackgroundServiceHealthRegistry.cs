using System.Collections.Concurrent;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Cardo.Platform.Health;

public sealed record BackgroundServiceHealthState(
    string Name,
    bool Healthy,
    string? Detail,
    DateTimeOffset UpdatedAt,
    DateTimeOffset ExpiresAt);

/// <summary>关键后台服务上报最近一轮运行结果，供就绪检查聚合。</summary>
public sealed class BackgroundServiceHealthRegistry
{
    private readonly ConcurrentDictionary<string, BackgroundServiceHealthState> _states =
        new(StringComparer.Ordinal);

    public void Report(
        string name,
        bool healthy,
        string? detail = null,
        TimeSpan? validFor = null)
        => _states[name] = new BackgroundServiceHealthState(
            name,
            healthy,
            detail,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.Add(validFor ?? TimeSpan.FromMinutes(2)));

    public IReadOnlyList<BackgroundServiceHealthState> Snapshot()
        => _states.Values.OrderBy(x => x.Name, StringComparer.Ordinal).ToList();
}

/// <summary>聚合后台服务上报状态；不健康或超过上报有效期都判定为降级。</summary>
public sealed class BackgroundServiceHealthCheck(BackgroundServiceHealthRegistry registry) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var states = registry.Snapshot();
        var failed = states.Where(x => !x.Healthy).ToList();
        var stale = states.Where(x => x.Healthy && x.ExpiresAt <= now).ToList();

        if (failed.Count == 0 && stale.Count == 0)
        {
            return Task.FromResult(HealthCheckResult.Healthy("后台服务运行正常。"));
        }

        var parts = new List<string>(2);
        if (failed.Count > 0)
        {
            parts.Add($"异常：{string.Join("、", failed.Select(x => x.Name))}");
        }

        if (stale.Count > 0)
        {
            parts.Add($"超时未上报：{string.Join("、", stale.Select(x => x.Name))}");
        }

        return Task.FromResult(HealthCheckResult.Degraded(
            $"后台服务{string.Join("；", parts)}。",
            data: new Dictionary<string, object>
            {
                ["code"] = stale.Count > 0 && failed.Count == 0 ? "background_service_stale" : "background_service_degraded",
                ["remediation"] = "检查对应后台任务的配置与依赖日志；确认队列或上游服务可用。",
            }));
    }
}
