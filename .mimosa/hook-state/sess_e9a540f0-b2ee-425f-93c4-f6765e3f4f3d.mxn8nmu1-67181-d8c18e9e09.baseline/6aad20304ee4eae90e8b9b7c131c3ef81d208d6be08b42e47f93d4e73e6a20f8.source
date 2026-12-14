using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Cardo.Host.Infrastructure;

/// <summary>
/// 存活/就绪端点：<c>/health</c> 匿名但只返回状态词，不携带异常与依赖信息；
/// <c>/health/details</c> 需要 platform.admin，返回检查项与描述。
/// </summary>
public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapCardoHealth(this IEndpointRouteBuilder app)
    {
        app.MapGet("/health", async (HealthCheckService health, CancellationToken cancellationToken) =>
        {
            var report = await health.CheckHealthAsync(cancellationToken);
            var statusCode = report.Status == HealthStatus.Healthy
                ? StatusCodes.Status200OK
                : StatusCodes.Status503ServiceUnavailable;

            return Results.Json(new { status = report.Status.ToString() }, statusCode: statusCode);
        }).AllowAnonymous();

        app.MapGet("/health/details", async (HealthCheckService health, CancellationToken cancellationToken) =>
        {
            var report = await health.CheckHealthAsync(cancellationToken);
            var statusCode = report.Status == HealthStatus.Healthy
                ? StatusCodes.Status200OK
                : StatusCodes.Status503ServiceUnavailable;

            return Results.Json(
                new
                {
                    status = report.Status.ToString(),
                    totalDurationMs = (long)report.TotalDuration.TotalMilliseconds,
                    checks = report.Entries.Select(entry => new
                    {
                        name = entry.Key,
                        status = entry.Value.Status.ToString(),
                        description = entry.Value.Description,
                    }),
                },
                statusCode: statusCode);
        }).RequireAuthorization(PermissionPolicies.For(CardoPermissions.PlatformAdmin));

        return app;
    }
}
