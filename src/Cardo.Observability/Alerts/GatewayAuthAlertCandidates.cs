using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Observability.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.Alerts;

/// <summary>cardo-auth 低基数 rollup → 拒绝率、依赖错误、刷新失败、熔断与未知 reason 候选。</summary>
public sealed class GatewayAuthAlertCandidates(IOptions<PlatformAlertOptions> options)
{
    private static readonly HashSet<string> KnownReasons = new(StringComparer.Ordinal)
    {
        "ok", "missing_token", "invalid_token", "revoked", "insufficient_scope",
        "method_not_allowed", "redis_unavailable", "idp_unavailable", "internal_error",
        "jwt_unavailable", "jwt_expired", "fallback_limited", "http_error",
    };

    private readonly PlatformAlertOptions _options = options.Value;

    private static readonly string[] MetricKinds =
    [
        PlatformAlertKinds.GatewayDenyRate,
        PlatformAlertKinds.GatewayRedisUnavailable,
        PlatformAlertKinds.GatewayIdpUnavailable,
        PlatformAlertKinds.GatewayRefreshFailure,
        PlatformAlertKinds.GatewayBreakerOpen,
        PlatformAlertKinds.GatewayUnknownReason,
    ];

    public async Task<(
        List<PlatformAlertCandidate> Candidates,
        HashSet<string> EvaluatedKinds,
        HashSet<string> UnavailableKeys)>
        CollectAsync(CardoDbContext db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var candidates = new List<PlatformAlertCandidate>();
        var evaluatedKinds = new HashSet<string>(StringComparer.Ordinal);
        var unavailableKeys = new HashSet<string>(StringComparer.Ordinal);

        var deployments = await db.GatewayDeployments
            .AsNoTracking()
            .Where(x => x.DeletedAt == null && x.Kind == GatewayKinds.Managed)
            .Select(x => new { x.Id, x.Name })
            .ToListAsync(cancellationToken);
        if (deployments.Count == 0)
        {
            return (candidates, evaluatedKinds, unavailableKeys);
        }

        evaluatedKinds.Add(PlatformAlertKinds.GatewayScrapeFailed);
        var windowStart = now.AddMinutes(-_options.WindowMinutes);
        var rollups = await db.GatewayMetricRollups
            .AsNoTracking()
            .Where(x => x.BucketAt >= windowStart && x.BucketAt <= now)
            .ToListAsync(cancellationToken);

        if (rollups.Count == 0)
        {
            foreach (var deployment in deployments)
            {
                AddUnavailable(unavailableKeys, deployment.Id);
                candidates.Add(ScrapeFailureCandidate(deployment.Id, deployment.Name, "指标窗口内无任何采集记录"));
            }

            return (candidates, evaluatedKinds, unavailableKeys);
        }

        foreach (var deployment in deployments)
        {
            var group = rollups.Where(x => x.DeploymentId == deployment.Id).ToList();
            if (group.Count == 0)
            {
                AddUnavailable(unavailableKeys, deployment.Id);
                candidates.Add(ScrapeFailureCandidate(deployment.Id, deployment.Name, "指标窗口内无任何采集记录"));
                continue;
            }

            if (!group.Any(x => x.ScrapeOk))
            {
                AddUnavailable(unavailableKeys, deployment.Id);
                var error = group.LastOrDefault(x => !string.IsNullOrWhiteSpace(x.Error))?.Error ?? "全部抓取失败";
                candidates.Add(ScrapeFailureCandidate(deployment.Id, deployment.Name, error));
                continue;
            }

            evaluatedKinds.UnionWith(MetricKinds);
            var successful = group.Where(x => x.ScrapeOk).ToList();
            var requests = successful.Sum(x => x.Requests);
            var denied = successful.Sum(x => x.Denied);
            var redis = successful.Sum(x => x.RedisUnavailable);
            var idp = successful.Sum(x => x.IdpUnavailable);
            var refreshFail = successful.Sum(x => x.RefreshFail);
            var breaker = successful.Sum(x => x.BreakerOpen);
            var reasons = new Dictionary<string, long>(StringComparer.Ordinal);

            foreach (var rollup in successful)
            {
                foreach (var (reason, count) in ParseReasons(rollup.ReasonCounts))
                {
                    reasons[reason] = reasons.GetValueOrDefault(reason) + count;
                }
            }

            var name = deployment.Name;

            // requests=0 时比例无定义，必须显式跳过，避免未来把阈值配置为 0 时出现除零。
            if (requests > 0
                && requests >= _options.DenyRateMinRequests
                && denied / (double)requests >= _options.DenyRateThreshold)
            {
                candidates.Add(new PlatformAlertCandidate(
                    PlatformAlertKinds.GatewayDenyRate,
                    "gateway",
                    deployment.Id.ToString(),
                    name,
                    PlatformAlertSeverities.Warning,
                    $"网关 {name} 拒绝率 {denied * 100d / requests:0.#}%（{denied}/{requests}）",
                    AlertCandidateDetail.From(new
                    {
                        deployment_id = deployment.Id,
                        requests,
                        denied,
                        deny_rate = Math.Round(denied / (double)requests, 4),
                        window_minutes = _options.WindowMinutes,
                        query = $"source=gateway&gateway_id={Uri.EscapeDataString(name)}",
                    })));
            }

            if (redis >= _options.RedisUnavailableThreshold)
            {
                candidates.Add(GatewayCandidate(
                    PlatformAlertKinds.GatewayRedisUnavailable,
                    deployment.Id,
                    name,
                    PlatformAlertSeverities.Critical,
                    $"网关 {name} Redis 映射不可用 {redis} 次",
                    reasons));
            }

            if (idp >= _options.IdpUnavailableThreshold)
            {
                candidates.Add(GatewayCandidate(
                    PlatformAlertKinds.GatewayIdpUnavailable,
                    deployment.Id,
                    name,
                    PlatformAlertSeverities.Critical,
                    $"网关 {name} IdP resolve 不可用 {idp} 次",
                    reasons));
            }

            if (refreshFail >= _options.RefreshFailureThreshold)
            {
                candidates.Add(GatewayCandidate(
                    PlatformAlertKinds.GatewayRefreshFailure,
                    deployment.Id,
                    name,
                    PlatformAlertSeverities.Warning,
                    $"网关 {name} 刷新失败 {refreshFail} 次",
                    reasons));
            }

            if (breaker > 0)
            {
                candidates.Add(GatewayCandidate(
                    PlatformAlertKinds.GatewayBreakerOpen,
                    deployment.Id,
                    name,
                    PlatformAlertSeverities.Warning,
                    $"网关 {name} Redis 熔断打开 {breaker} 次",
                    reasons));
            }

            var unknown = reasons.Keys.Where(x => !KnownReasons.Contains(x)).ToList();
            if (unknown.Count > 0)
            {
                candidates.Add(GatewayCandidate(
                    PlatformAlertKinds.GatewayUnknownReason,
                    deployment.Id,
                    name,
                    PlatformAlertSeverities.Warning,
                    $"网关 {name} 出现未知拒绝原因：{string.Join(", ", unknown)}",
                    reasons));
            }
        }

        return (candidates, evaluatedKinds, unavailableKeys);
    }

    private static void AddUnavailable(HashSet<string> unavailableKeys, Guid deploymentId)
    {
        foreach (var kind in MetricKinds)
        {
            unavailableKeys.Add($"{kind}|gateway|{deploymentId}");
        }
    }

    private static PlatformAlertCandidate ScrapeFailureCandidate(Guid deploymentId, string name, string error)
        => new(
            PlatformAlertKinds.GatewayScrapeFailed,
            "gateway",
            deploymentId.ToString(),
            name,
            PlatformAlertSeverities.Warning,
            $"网关 {name} 指标采集失败：{error}",
            AlertCandidateDetail.From(new
            {
                deployment_id = deploymentId,
                error,
                window_minutes = 5,
                query = $"source=gateway&gateway_id={Uri.EscapeDataString(name)}",
            }));

    private PlatformAlertCandidate GatewayCandidate(
        string kind,
        Guid deploymentId,
        string name,
        string severity,
        string summary,
        IReadOnlyDictionary<string, long> reasons)
        => new(
            kind,
            "gateway",
            deploymentId.ToString(),
            name,
            severity,
            summary,
            AlertCandidateDetail.From(new
            {
                deployment_id = deploymentId,
                reasons,
                window_minutes = _options.WindowMinutes,
                query = $"source=gateway&gateway_id={Uri.EscapeDataString(name)}",
            }));

    private static Dictionary<string, long> ParseReasons(string json)
    {
        var result = new Dictionary<string, long>(StringComparer.Ordinal);

        try
        {
            using var document = JsonDocument.Parse(json);

            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Value.TryGetInt64(out var value))
                {
                    result[property.Name] = value;
                }
            }
        }
        catch (JsonException)
        {
            // 损坏的计数按 0 处理，避免告警评估整体失败。
        }

        return result;
    }
}
