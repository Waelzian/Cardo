using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class RegistryEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapRegistryEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/registry", ListAsync).RequireAuthorization(Read);
        app.MapGet("/api/gateway/registry/summary", SummaryAsync).RequireAuthorization(Read);
        app.MapGet("/api/gateway/registry/{id:guid}", GetAsync).RequireAuthorization(Read);
        app.MapPut("/api/gateway/deployments/{id:guid}/registry", UpdateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth);
    }

    private static async Task<IResult> ListAsync(
        Guid? environmentId,
        string? kind,
        string? health,
        int? page,
        int? pageSize,
        string? search,
        GatewayRegistryQueryService registry,
        CancellationToken cancellationToken)
        => Results.Ok(await registry.ListAsync(
            environmentId,
            kind,
            health,
            new PageQuery(page ?? 1, pageSize ?? 25, search),
            cancellationToken));

    private static async Task<IResult> SummaryAsync(
        GatewayRegistryQueryService registry,
        CancellationToken cancellationToken)
        => Results.Ok(await registry.SummaryAsync(cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        GatewayRegistryQueryService registry,
        CancellationToken cancellationToken)
        => Results.Ok(await registry.GetAsync(id, cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateGatewayRegistryRequest request,
        HttpContext context,
        GatewayRegistryService registry,
        CancellationToken cancellationToken)
        => Results.Ok(await registry.UpdateAsync(
            id,
            request,
            ActorContext.From(context),
            cancellationToken));
}
