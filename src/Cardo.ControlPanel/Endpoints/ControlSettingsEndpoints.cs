using System.Net.Mail;
using System.Security.Claims;
using Cardo.ControlPanel.Contracts;
using Cardo.ControlPanel.Services;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Errors;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.ControlPanel.Endpoints;

/// <summary>控制面平台设置：平台名、公开地址、告警 SMTP 与证书提醒。</summary>
public static class ControlSettingsEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.PlatformSettingsRead);
    private static readonly string Write = PermissionPolicies.For(CardoPermissions.PlatformSettingsWrite);

    public static void MapControlSettingsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/control/settings");

        group.MapGet("", GetAsync).RequireAuthorization(Read);
        group.MapPut("", UpdateAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/email/test", SendTestEmailAsync)
            .RequireAuthorization(Write)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> GetAsync(
        PlatformSettingsService settings,
        CancellationToken cancellationToken)
        => Results.Ok(await settings.GetAsync(cancellationToken));

    private static async Task<IResult> UpdateAsync(
        UpdateControlSettingsRequest request,
        PlatformSettingsService settings,
        ClaimsPrincipal principal,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var errors = PlatformSettingsService.Validate(request);
        if (errors.Count > 0)
        {
            throw new BusinessErrorException(
                400,
                ApiErrorCodes.ValidationFailed,
                "请求参数校验失败。",
                errors);
        }

        var response = await settings.UpdateAsync(
            request,
            Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)
                ? actorId
                : null,
            principal.Identity?.Name,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return Results.Ok(response);
    }

    private static async Task<IResult> SendTestEmailAsync(
        ControlTestEmailRequest request,
        PlatformSettingsService settings,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.To) || !MailAddress.TryCreate(request.To, out _))
        {
            throw new BusinessErrorException(
                400,
                ApiErrorCodes.ValidationFailed,
                "请求参数校验失败。",
                new Dictionary<string, string[]>
                {
                    ["to"] = ["收件邮箱不合法。"],
                });
        }

        return Results.Ok(await settings.SendTestEmailAsync(request.To, cancellationToken));
    }
}
