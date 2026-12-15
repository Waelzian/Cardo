using System.Collections.Concurrent;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Cardo.Platform.Health;

public sealed record BackgroundServiceHealthState(
    string Name,
    bool Healthy,
    string? Detail,
    DateTimeOffset UpdatedAt);

/// <summary>关键后台服务上报最近一轮运行结果，供就绪检查聚合。</summary>
public sealed class BackgroundServiceHealthRegistry
{
    private readonly ConcurrentDictionary<string, BackgroundServiceHealthState> _states =
        new(StringComparer.Ordinal);

    public void Report(string name, bool healthy, string? detail = null)
        => _states[name] = new BackgroundServiceHealthState(
            name,
            healthy,
            detail,
            DateTimeOffset.UtcNow);

    public IReadOnlyList<BackgroundServiceHealthState> Snapshot()
        => _states.Values.OrderBy(x => x.Name, StringComparer.Ordinal).ToList();
}

/// <summary>把所有后台服务上报状态聚合为一个就绪检查项；无上报视为正常。</summary>
public sealed class BackgroundServiceHealthCheck(BackgroundServiceHealthRegistry registry) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var failed = registry.Snapshot().Where(x => !x.Healthy).ToList();

        if (failed.Count == 0)
        {
            return Task.FromResult(HealthCheckResult.Healthy("后台服务运行正常。"));
        }

        var description = $"后台服务异常：{string.Join("、", failed.Select(x => x.Name))}。";
        return Task.FromResult(HealthCheckResult.Degraded(
            description,
            data: new Dictionary<string, object>
            {
                ["code"] = "background_service_degraded",
                ["remediation"] = "检查对应后台任务的配置与依赖日志；确认队列或上游服务可用。",
            }));
    }
}
