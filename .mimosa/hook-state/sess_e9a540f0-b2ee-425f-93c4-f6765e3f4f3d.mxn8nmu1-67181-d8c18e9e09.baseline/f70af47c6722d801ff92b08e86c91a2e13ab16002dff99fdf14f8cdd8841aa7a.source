using Cardo.ControlPanel.Contracts;
using Cardo.ControlPanel.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.ControlPanel.Endpoints;

public static class AuditEndpoints
{
    public static void MapAuditEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/control/audit", QueryAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.AuditRead));
    }

    private static async Task<IResult> QueryAsync(
        string? action,
        Guid? actorId,
        string? actorName,
        string? targetType,
        string? targetId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        int? page,
        int? pageSize,
        AuditQueryService audit,
        CancellationToken cancellationToken)
        => Results.Ok(await audit.QueryAsync(
            new AuditQuery(action, actorId, actorName, targetType, targetId, from, to,
                page ?? 1, pageSize ?? 25),
            cancellationToken));
}
