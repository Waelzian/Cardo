using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Cardo.Observability.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.GatewayMetrics;

/// <summary>将 APISIX 指标快照写入 observe-gateway (VictoriaMetrics)，失败只记告警不阻断 PG rollup。</summary>
public sealed class GatewayMetricObserverWriter(
    IHttpClientFactory httpClientFactory,
    IOptionsMonitor<GatewayMetricsOptions> metricsOptions,
    IOptionsMonitor<GatewayLogStoreOptions> logStoreOptions,
    IConfiguration configuration,
    ILogger<GatewayMetricObserverWriter> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task WriteAsync(
        Guid deploymentId,
        Guid instanceId,
        DateTimeOffset sampledAt,
        GatewayScrapeSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        var baseUrl = metricsOptions.CurrentValue.IngestUrl?.Trim();
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            baseUrl = logStoreOptions.CurrentValue.Url?.Trim();
        }

        if (string.IsNullOrWhiteSpace(baseUrl)
            || (snapshot.HttpStatus.Count == 0
                && snapshot.LatencyBuckets.Count == 0
                && snapshot.Bandwidth.Count == 0
                && snapshot.Connections.Count == 0
                && snapshot.AuthRequests.Count == 0))
        {
            return;
        }

        var token = ResolveIngestToken();
        var payload = new
        {
            gateway_id = deploymentId.ToString("D"),
            instance_id = instanceId.ToString("D"),
            sampled_at = sampledAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            http_status = snapshot.HttpStatus.Select(x => new { code = x.Code, route = x.Route, service = x.Service, value = x.Value }),
            latency_buckets = snapshot.LatencyBuckets.Select(x => new { le = x.Le, route = x.Route, service = x.Service, value = x.Value }),
            bandwidth = snapshot.Bandwidth.Select(x => new { type = x.Type, route = x.Route, service = x.Service, value = x.Value }),
            connections = snapshot.Connections.Select(x => new { state = x.State, value = x.Value }),
            auth_requests = snapshot.AuthRequests.Select(x => new { result = x.Result, reason = x.Reason, value = x.Value }),
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, baseUrl.TrimEnd('/') + "/ingest/gateway/metrics")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload, JsonOptions), Encoding.UTF8, "application/json"),
        };
        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(1500, metricsOptions.CurrentValue.TimeoutMs)));

        try
        {
            var client = httpClientFactory.CreateClient("observability-gateway-metrics");
            using var response = await client.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("写入网关指标到 VictoriaMetrics 失败：status={Status} instance={InstanceId}",
                    (int)response.StatusCode, instanceId);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            logger.LogWarning(ex, "写入网关指标到 VictoriaMetrics 异常：instance={InstanceId}", instanceId);
        }
    }

    private string ResolveIngestToken()
    {
        var direct = metricsOptions.CurrentValue.IngestToken?.Trim();
        if (!string.IsNullOrWhiteSpace(direct))
        {
            return direct;
        }

        var serverObs = configuration["Server:Telemetry:Observer:IngestToken"]?.Trim();
        if (!string.IsNullOrWhiteSpace(serverObs))
        {
            return serverObs;
        }

        return configuration["Gateway:LogPipeline:Token"]?.Trim() ?? string.Empty;
    }
}
