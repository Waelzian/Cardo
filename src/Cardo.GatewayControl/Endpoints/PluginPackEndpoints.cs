using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class PluginPackEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.GatewayRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.GatewayWrite);

    public static void MapPluginPackEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/gateway/plugin-packs");

        group.MapGet("", ListAsync).RequireAuthorization(Read);
        group.MapGet("/{id:guid}", GetAsync).RequireAuthorization(Read);
        group.MapPost("", CreateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPut("/{id:guid}", UpdateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapDelete("/{id:guid}", DeleteAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/import", ImportAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListAsync(
        PluginPackService packs,
        CancellationToken cancellationToken)
        => Results.Ok(await packs.ListAsync(cancellationToken));

    private static async Task<IResult> GetAsync(
        Guid id,
        PluginPackService packs,
        CancellationToken cancellationToken)
        => Results.Ok(await packs.GetAsync(id, cancellationToken));

    private static async Task<IResult> CreateAsync(
        PluginPackUpsertRequest request,
        HttpContext context,
        PluginPackService packs,
        CancellationToken cancellationToken)
        => Results.Ok(await packs.CreateAsync(request, ActorContext.From(context), cancellationToken));

    private static async Task<IResult> UpdateAsync(
        Guid id,
        PluginPackUpsertRequest request,
        HttpContext context,
        PluginPackService packs,
        CancellationToken cancellationToken)
        => Results.Ok(await packs.UpdateAsync(id, request, ActorContext.From(context), cancellationToken));

    private static async Task<IResult> DeleteAsync(
        Guid id,
        HttpContext context,
        PluginPackService packs,
        CancellationToken cancellationToken)
    {
        await packs.DeleteAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ImportAsync(
        PluginPackImportRequest request,
        HttpContext context,
        PluginPackService packs,
        CancellationToken cancellationToken)
        => Results.Ok(await packs.ImportAsync(request, ActorContext.From(context), cancellationToken));
}
