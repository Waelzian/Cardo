using Cardo.Observability.Infrastructure;
using Cardo.Platform.Health;
using Cardo.ServerControl.Contracts;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Cardo.Host.Infrastructure.HealthChecks;

/// <summary>已启用的 ClickHouse 日志或遥测存储可达性；不可达只降级，不阻止服务启动。</summary>
public sealed class ClickHouseReadinessHealthCheck(
    IOptionsMonitor<GatewayLogStoreOptions> logStore,
    IOptionsMonitor<ServerTelemetryOptions> telemetry,
    IHttpClientFactory httpClientFactory,
    ILogger<ClickHouseReadinessHealthCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var targets = new List<(string Name, string Url, string User, string Password)>();
        var logs = logStore.CurrentValue;
        if (logs.Enabled && !string.IsNullOrWhiteSpace(logs.Url))
        {
            targets.Add(("日志存储", logs.Url, logs.Username, logs.Password));
        }

        var server = telemetry.CurrentValue;
        if (server.ClickHouse.Enabled
            && !string.IsNullOrWhiteSpace(server.ClickHouse.Url)
            && (server.WritesClickHouse || server.ReadsClickHouse))
        {
            targets.Add(("服务器遥测", server.ClickHouse.Url, server.ClickHouse.Username, server.ClickHouse.Password));
        }

        if (targets.Count == 0)
        {
            return HealthCheckResult.Healthy("未启用 ClickHouse 存储。");
        }

        var client = httpClientFactory.CreateClient();
        var failed = new List<string>();

        foreach (var target in targets)
        {
            if (!await ProbeAsync(client, target.Url, target.User, target.Password, cancellationToken))
            {
                failed.Add(target.Name);
            }
        }

        if (failed.Count == 0)
        {
            return HealthCheckResult.Healthy("ClickHouse 连接正常。");
        }

        logger.LogWarning("ClickHouse 就绪检查失败：{Targets}", string.Join("、", failed));
        return HealthCheckData.Degraded(
            $"ClickHouse 不可达（{string.Join("、", failed)}）。",
            "clickhouse_unavailable",
            "确认 ClickHouse 容器运行且 Observability:LogStore 与 Server:Telemetry:ClickHouse 的地址和账号正确。");
    }

    private static async Task<bool> ProbeAsync(
        HttpClient client,
        string baseUrl,
        string user,
        string password,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));

        try
        {
            var uri = new Uri($"{baseUrl.TrimEnd('/')}/?query=SELECT%201");
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            if (!string.IsNullOrWhiteSpace(user))
            {
                request.Headers.Add("X-ClickHouse-User", user);
            }

            if (!string.IsNullOrWhiteSpace(password))
            {
                request.Headers.Add("X-ClickHouse-Key", password);
            }

            using var response = await client.SendAsync(request, timeout.Token);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is not OperationCanceledException
                                   || !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
