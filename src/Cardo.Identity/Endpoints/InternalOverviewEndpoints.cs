using Cardo.Identity.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Cardo.Identity.Endpoints;

/// <summary>IdP 概览内部接口：Control Plane 的全局概览通过服务令牌聚合身份统计。</summary>
public static class InternalOverviewEndpoints
{
    public static void MapInternalOverviewEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/internal/overview", HandleAsync);
    }

    private static async Task<IResult> HandleAsync(
        HttpContext context,
        IOptions<IdpOptions> options,
        IIdentityOverviewProvider overview,
        CancellationToken cancellationToken)
    {
        var denied = InternalApiAuth.Authorize(context, options.Value);
        if (denied is not null)
        {
            return denied;
        }

        return Results.Ok(await overview.GetAsync(cancellationToken));
    }
}
