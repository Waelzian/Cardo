using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

public static class BlocklistEndpoints
{
    public static void MapBlocklistEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/gateway/deployments/{deploymentId:guid}/blocklist", AddAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> AddAsync(
        Guid deploymentId,
        AddBlocklistRequest request,
        HttpContext context,
        GatewayBlocklistService blocklist,
        CancellationToken cancellationToken)
        => Results.Ok(await blocklist.AddAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));
}
