using Cardo.Identity.Services;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Cardo.Identity.Endpoints;

/// <summary>IdP 内部接口：判断除指定用户外是否还有可审批管理员。</summary>
public static class InternalApprovalPeersEndpoints
{
    public static void MapInternalApprovalPeersEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/internal/approval-peers", HandleAsync);
    }

    private static async Task<IResult> HandleAsync(
        Guid? exclude,
        HttpContext context,
        IOptions<IdpOptions> options,
        ApprovalPeerService peers,
        CancellationToken cancellationToken)
    {
        var denied = InternalApiAuth.Authorize(context, options.Value);
        if (denied is not null)
        {
            return denied;
        }

        if (exclude is not { } userId)
        {
            throw BusinessErrorException.Invalid("invalid_exclude", "exclude 必须是用户 UUID。");
        }

        var hasOther = await peers.HasOtherApproverAsync(userId, cancellationToken);
        return Results.Ok(new ApprovalPeerResponse(hasOther));
    }

    private sealed record ApprovalPeerResponse(bool HasOtherApprovers);
}
