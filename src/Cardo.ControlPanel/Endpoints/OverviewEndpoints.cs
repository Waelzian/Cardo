using System.Reflection;
using Cardo.ControlPanel.Contracts;
using Cardo.Identity.Services;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.ControlPanel.Endpoints;

public static class OverviewEndpoints
{
    public static void MapOverviewEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/control/overview", GetAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.PlatformRead));
    }

    private static async Task<IResult> GetAsync(
        IdentityOverviewService identity,
        IGatewayOverviewProvider gateway,
        IServerOverviewProvider servers,
        IClock clock,
        CancellationToken cancellationToken)
    {
        var version = typeof(OverviewEndpoints).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? "0.0.0";

        return Results.Ok(new OverviewResponse(
            "Cardo",
            version,
            clock.UtcNow,
            await identity.GetAsync(cancellationToken),
            await gateway.GetAsync(cancellationToken),
            await servers.GetAsync(cancellationToken)));
    }
}
