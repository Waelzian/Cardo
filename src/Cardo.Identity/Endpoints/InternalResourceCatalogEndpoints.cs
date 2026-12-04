using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Cardo.Identity.Endpoints;

/// <summary>IdP 业务资源目录内部接口。网关模块校验资源绑定与 Scope 归属时使用。</summary>
public static class InternalResourceCatalogEndpoints
{
    public static void MapInternalResourceCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/internal/resources", HandleAsync);
    }

    private static async Task<IResult> HandleAsync(
        HttpContext context,
        IOptions<IdpOptions> options,
        IResourceCatalog catalog,
        CancellationToken cancellationToken)
    {
        var denied = InternalApiAuth.Authorize(context, options.Value);
        if (denied is not null)
        {
            return denied;
        }

        return Results.Ok(await catalog.ListAsync(cancellationToken));
    }
}
