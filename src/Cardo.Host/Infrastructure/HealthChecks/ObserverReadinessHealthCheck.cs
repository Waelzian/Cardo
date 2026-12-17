using Cardo.Observability.Infrastructure;
using Cardo.Platform.Health;
using Cardo.ServerControl.Contracts;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Cardo.Host.Infrastructure.HealthChecks;

/// <summary>Cardo Observer 观测底座（observe-gateway → Victoria*）就绪检查；不可达只降级，不阻止启动。</summary>
public sealed class ObserverReadinessHealthCheck(
    IOptionsMonitor<GatewayLogStoreOptions> logStore,
    IOptionsMonitor<ServerTelemetryOptions> telemetry,
    IHttpClientFactory httpClientFactory,
    ILogger<ObserverReadinessHealthCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var targets = new List<(string Name, string Url)>();
        var logs = logStore.CurrentValue;
        if (logs.Enabled && !string.IsNullOrWhiteSpace(logs.Url))
        {
            targets.Add(("网关日志", logs.Url));
        }

        var server = telemetry.CurrentValue;
        if (server.Observer.Enabled
            && !string.IsNullOrWhiteSpace(server.Observer.Url)
            && (server.WritesObserver || server.ReadsObserver))
        {
            targets.Add(("服务器遥测", server.Observer.Url));
        }

        if (targets.Count == 0)
        {
            return HealthCheckResult.Healthy("未启用 Observer 观测存储。");
        }

        var client = httpClientFactory.CreateClient();
        var failed = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var target in targets)
        {
            if (!seen.Add(target.Url))
            {
                continue;
            }

            if (!await ProbeAsync(client, target.Url, cancellationToken))
            {
                failed.Add(target.Name);
            }
        }

        if (failed.Count == 0)
        {
            return HealthCheckResult.Healthy("Observer 观测底座连接正常。");
        }

        logger.LogWarning("Observer 就绪检查失败：{Targets}", string.Join("、", failed));
        return HealthCheckData.Degraded(
            $"Observer 观测底座不可达（{string.Join("、", failed)}）。",
            "observer_unavailable",
            "确认 observe-gateway、VictoriaMetrics、VictoriaLogs、VictoriaTraces 与 vmalert 正在运行，并检查 Observability:LogStore:Url 与 Server:Telemetry:Observer:Url。");
    }

    private static async Task<bool> ProbeAsync(
        HttpClient client,
        string baseUrl,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));

        try
        {
            using var response = await client.GetAsync(
                baseUrl.TrimEnd('/') + "/health/ready",
                timeout.Token);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is not OperationCanceledException
                                   || !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
