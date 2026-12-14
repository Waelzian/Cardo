using System.Text;
using Cardo.Observability.Contracts;
using Cardo.Observability.Infrastructure;
using Cardo.Observability.SecurityAudit;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Observability.SecurityAudit;

/// <summary>安全审计中心三 Tab 的统一查询入口；三个源各自分页。</summary>
public static class SecurityAuditEndpoints
{
    public static void MapSecurityAuditEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/security-audit")
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.AuditRead));

        group.MapGet("/sources", GetSourcesAsync);

        group.MapGet("/{source}", QueryAsync);

        group.MapGet("/{source}/export", ExportAsync);
    }

    private static async Task<IResult> GetSourcesAsync(
        SecurityAuditService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.GetSourcesAsync(cancellationToken));

    private static async Task<IResult> QueryAsync(
        string source,
        DateTimeOffset? from,
        DateTimeOffset? to,
        string? cursor,
        int? limit,
        string? action,
        string? actor_id,
        string? result,
        string? category,
        string? gateway_id,
        string? route_id,
        string? request_id,
        int? status,
        string? reason,
        HttpContext context,
        SecurityAuditService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.QueryAsync(
            BuildQuery(
                source,
                from,
                to,
                cursor,
                limit,
                action,
                actor_id,
                result,
                category,
                gateway_id,
                route_id,
                request_id,
                status,
                reason),
            AuditActorContext.From(context),
            cancellationToken));

    private static async Task<IResult> ExportAsync(
        string source,
        DateTimeOffset? from,
        DateTimeOffset? to,
        string? action,
        string? actor_id,
        string? result,
        string? category,
        string? gateway_id,
        string? route_id,
        string? request_id,
        int? status,
        string? reason,
        HttpContext context,
        SecurityAuditService service,
        CancellationToken cancellationToken)
    {
        var csv = await service.ExportCsvAsync(
            BuildQuery(
                source,
                from,
                to,
                null,
                200,
                action,
                actor_id,
                result,
                category,
                gateway_id,
                route_id,
                request_id,
                status,
                reason),
            AuditActorContext.From(context),
            cancellationToken);

        return Results.File(
            Encoding.UTF8.GetBytes(csv),
            "text/csv; charset=utf-8",
            $"security-audit-{source}-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}.csv");
    }

    private static SecurityAuditQuery BuildQuery(
        string source,
        DateTimeOffset? from,
        DateTimeOffset? to,
        string? cursor,
        int? limit,
        string? action,
        string? actorId,
        string? result,
        string? category,
        string? gatewayId,
        string? routeId,
        string? requestId,
        int? status,
        string? reason)
    {
        Guid? parsedActorId = null;
        if (!string.IsNullOrWhiteSpace(actorId))
        {
            if (!Guid.TryParse(actorId, out var value))
            {
                throw BusinessErrorException.Invalid("invalid_actor_id", "actor_id 必须是 UUID。");
            }

            parsedActorId = value;
        }

        if (status is < 100 or > 599)
        {
            throw BusinessErrorException.Invalid("invalid_status", "status 必须在 100–599 之间。");
        }

        return new SecurityAuditQuery(
            source,
            from ?? default,
            to ?? default,
            cursor,
            limit ?? 0,
            action,
            parsedActorId,
            result,
            category,
            gatewayId,
            routeId,
            requestId,
            status,
            reason);
    }
}
