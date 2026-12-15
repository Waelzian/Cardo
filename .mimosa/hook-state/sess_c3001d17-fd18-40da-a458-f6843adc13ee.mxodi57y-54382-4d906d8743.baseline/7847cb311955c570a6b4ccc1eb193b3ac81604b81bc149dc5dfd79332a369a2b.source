using Cardo.Identity.Contracts;
using Cardo.Identity.Security;
using Cardo.Identity.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Identity.Endpoints;

/// <summary>邀请链接的预览与接受。接受只设置初始密码，不改变邮箱验证状态。</summary>
public static class InvitationEndpoints
{
    public static void MapInvitationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth/invitations");

        group.MapGet("/{token}", PreviewAsync);
        group.MapPost("/{token}/accept", AcceptAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.PublicWrite);
    }

    private static async Task<IResult> PreviewAsync(
        string token,
        InvitationService invitations,
        CancellationToken cancellationToken)
    {
        var preview = await invitations.PreviewAsync(token, cancellationToken);
        if (preview is null)
        {
            return LoginResultMapper.Error(
                StatusCodes.Status404NotFound,
                "invalid_invitation",
                "邀请链接无效或已过期。");
        }

        return Results.Ok(new InvitationPreviewResponse(
            preview.UserName,
            preview.DisplayName,
            preview.Email,
            preview.ExpiresAt));
    }

    private static async Task<IResult> AcceptAsync(
        string token,
        AcceptInvitationRequest request,
        InvitationService invitations,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(request.Password)
            || request.Password.Length > PasswordPolicy.MaxLength)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["password"] = ["密码不符合要求。"],
            });
        }

        var userName = await invitations.AcceptAsync(
            token,
            request.Password,
            httpContext.GetClientIp(),
            cancellationToken);

        return Results.Ok(new InvitationAcceptedResponse(userName));
    }
}
