using Cardo.Identity.Contracts;
using Cardo.Identity.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Cardo.Identity.Endpoints;

/// <summary>
/// 控制面启动时同步面板 OIDC 客户端回调。只允许内网 + 服务令牌；
/// 密钥不匹配返回 409，由控制面提示用 break-glass 处理，不静默改写。
/// </summary>
public static class InternalPanelClientEndpoints
{
    public static void MapInternalPanelClientEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/internal/panel-client");

        group.MapPut("", SyncAsync);
    }

    private static async Task<IResult> SyncAsync(
        PanelClientRegistration request,
        HttpContext context,
        IOptions<IdpOptions> options,
        IdpPanelClientService panelClients,
        CancellationToken cancellationToken)
    {
        var denied = InternalApiAuth.Authorize(context, options.Value);
        if (denied is not null)
        {
            return denied;
        }

        return Results.Ok(await panelClients.EnsureAsync(
            request,
            actorId: null,
            allowSecretUpdate: false,
            cancellationToken));
    }
}
