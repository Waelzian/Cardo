using Cardo.Platform.Security;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.ServerControl.Endpoints;

/// <summary>告警规则与事件。规则写操作要求 servers.write，事件只读。</summary>
public static class AlertEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.ServersRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.ServersWrite);

    public static void MapAlertEndpoints(this IEndpointRouteBuilder app)
    {
        var rules = app.MapGroup("/api/servers/alert-rules");
        rules.MapGet(string.Empty, ListRulesAsync).RequireAuthorization(Read);
        rules.MapPost(string.Empty, CreateRuleAsync).RequireAuthorization(Write);
        rules.MapPut("/{id:guid}", UpdateRuleAsync).RequireAuthorization(Write);
        rules.MapDelete("/{id:guid}", DeleteRuleAsync).RequireAuthorization(Write);

        app.MapGet("/api/servers/alert-events", ListEventsAsync).RequireAuthorization(Read);
    }

    private static async Task<IResult> ListRulesAsync(
        AlertRuleService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.ListAsync(cancellationToken));

    private static async Task<IResult> CreateRuleAsync(
        AlertRuleRequest request,
        HttpContext context,
        AlertRuleService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.CreateAsync(request, ActorContext.From(context), cancellationToken));

    private static async Task<IResult> UpdateRuleAsync(
        Guid id,
        AlertRuleRequest request,
        HttpContext context,
        AlertRuleService service,
        CancellationToken cancellationToken)
        => Results.Ok(await service.UpdateAsync(id, request, ActorContext.From(context), cancellationToken));

    private static async Task<IResult> DeleteRuleAsync(
        Guid id,
        HttpContext context,
        AlertRuleService service,
        CancellationToken cancellationToken)
    {
        await service.DeleteAsync(id, ActorContext.From(context), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ListEventsAsync(
        string? state,
        int? limit,
        string? cursor,
        AlertEventStore store,
        CancellationToken cancellationToken)
        => Results.Ok(await store.ListAsync(state, limit, cursor, cancellationToken));
}
