using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Cardo.Host.Infrastructure;

/// <summary>
/// 存活/就绪端点：/health/live 永远只反映进程存活；/health/ready 聚合并返回
/// 依赖、配置自检与后台服务的降级项。保留 /health 作为 /health/ready 兼容别名。
/// </summary>
public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapCardoHealth(this IEndpointRouteBuilder app)
    {
        app.MapGet("/health/live", () => Results.Ok(new { status = "healthy" })).AllowAnonymous();
        app.MapGet("/health", ReadyAsync).AllowAnonymous();
        app.MapGet("/health/ready", ReadyAsync).AllowAnonymous();

        app.MapGet("/health/details", async (HealthCheckService health, CancellationToken cancellationToken) =>
        {
            var report = await health.CheckHealthAsync(
                entry => entry.Tags.Contains("ready"),
                cancellationToken);
            var (statusCode, payload) = BuildPayload(report);
            return Results.Json(payload, statusCode: statusCode);
        }).RequireAuthorization(PermissionPolicies.For(CardoPermissions.PlatformAdmin));

        return app;
    }

    private static async Task<IResult> ReadyAsync(
        HealthCheckService health,
        CancellationToken cancellationToken)
    {
        var report = await health.CheckHealthAsync(
            entry => entry.Tags.Contains("ready"),
            cancellationToken);
        var (statusCode, payload) = BuildPayload(report);
        return Results.Json(payload, statusCode: statusCode);
    }

    private static (int StatusCode, object Payload) BuildPayload(HealthReport report)
    {
        var status = report.Status switch
        {
            HealthStatus.Healthy => "healthy",
            HealthStatus.Degraded => "degraded",
            _ => "unhealthy",
        };

        var statusCode = report.Status == HealthStatus.Unhealthy
            ? StatusCodes.Status503ServiceUnavailable
            : StatusCodes.Status200OK;

        var checks = report.Entries
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString().ToLowerInvariant(),
                code = entry.Value.Data.TryGetValue("code", out var code) && code is string text
                    ? text
                    : entry.Key,
                message = entry.Value.Description,
                remediation = entry.Value.Data.TryGetValue("remediation", out var remediation)
                              && remediation is string hint
                    ? hint
                    : null,
            })
            .ToList();

        return (statusCode, new
        {
            status,
            totalDurationMs = (long)report.TotalDuration.TotalMilliseconds,
            checks,
        });
    }
}
