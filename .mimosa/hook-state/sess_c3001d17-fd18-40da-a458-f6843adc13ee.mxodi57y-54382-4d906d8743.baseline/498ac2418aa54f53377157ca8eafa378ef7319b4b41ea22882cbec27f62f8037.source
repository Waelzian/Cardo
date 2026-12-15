using Cardo.Shared;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Cardo.IdpHost.Infrastructure;

/// <summary>IdP 存活与就绪端点；保留 /health 兼容旧探针。</summary>
public static class IdpHealthEndpoints
{
    public static IEndpointRouteBuilder MapIdpHealth(this IEndpointRouteBuilder app)
    {
        app.MapGet("/health/live", () => Results.Ok(new { status = "healthy", service = "cardo-idp" }))
            .AllowAnonymous();
        app.MapGet("/health", ReadyAsync).AllowAnonymous();
        app.MapGet("/health/ready", ReadyAsync).AllowAnonymous();
        return app;
    }

    private static async Task<IResult> ReadyAsync(
        HealthCheckService health,
        CancellationToken cancellationToken)
    {
        var report = await health.CheckHealthAsync(
            entry => entry.Tags.Contains("ready"),
            cancellationToken);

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

        return Results.Json(
            new
            {
                status,
                service = "cardo-idp",
                totalDurationMs = (long)report.TotalDuration.TotalMilliseconds,
                checks,
            },
            statusCode: statusCode);
    }
}
