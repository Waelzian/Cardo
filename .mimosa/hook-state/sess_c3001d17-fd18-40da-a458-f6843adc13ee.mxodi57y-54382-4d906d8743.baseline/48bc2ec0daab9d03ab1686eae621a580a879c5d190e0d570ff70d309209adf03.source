using Cardo.Platform;
using Cardo.Identity.Settings;
using Microsoft.AspNetCore.Http;

namespace Cardo.Identity.Endpoints;

/// <summary>协议端点共用的就绪检查：未初始化或缺少 issuer 时返回 503。</summary>
public sealed class OidcReadyFilter(IdpSettingsStore settings) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var snapshot = await settings.GetAsync(context.HttpContext.RequestAborted);

        if (!snapshot.IsInitialized || string.IsNullOrWhiteSpace(snapshot.Issuer))
        {
            return Results.Json(
                new
                {
                    error = "temporarily_unavailable",
                    error_description = "平台尚未完成初始化。",
                },
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return await next(context);
    }
}
