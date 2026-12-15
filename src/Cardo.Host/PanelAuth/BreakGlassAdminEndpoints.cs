using System.Security.Claims;
using System.Text.Json;
using Cardo.Identity.Security;
using Cardo.Platform;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.Host.PanelAuth;

public sealed record BreakGlassRotateRequest(string? Password);

public sealed record BreakGlassStatusResponse(
    bool Initialized,
    bool Enabled,
    DateTimeOffset? UpdatedAt);

public sealed record BreakGlassRotateResponse(string? GeneratedPassword);

/// <summary>
/// 面板管理员管理本地恢复口令。要求非 break-glass 面板会话、平台管理员，
/// 轮换/禁用/启用还需要 mfa 级强再认证。新口令只在生成时返回一次。
/// </summary>
public static class BreakGlassAdminEndpoints
{
    private static readonly string AdminOnly = PermissionPolicies.For(CardoPermissions.PlatformAdmin);

    public static void MapBreakGlassAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/panel/break-glass");

        group.MapGet("", GetStatusAsync)
            .RequireAuthorization(AdminOnly);
        group.MapPost("/rotate", RotateAsync)
            .RequireAuthorization(AdminOnly)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/disable", DisableAsync)
            .RequireAuthorization(AdminOnly)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        group.MapPost("/enable", EnableAsync)
            .RequireAuthorization(AdminOnly)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> GetStatusAsync(
        ClaimsPrincipal principal,
        BreakGlassService breakGlass,
        CancellationToken cancellationToken)
    {
        EnsureNotBreakGlass(principal);
        var status = await breakGlass.GetStatusAsync(cancellationToken);
        return Results.Ok(new BreakGlassStatusResponse(status.Initialized, status.Enabled, status.UpdatedAt));
    }

    private static async Task<IResult> RotateAsync(
        BreakGlassRotateRequest? request,
        ClaimsPrincipal principal,
        BreakGlassService breakGlass,
        AuditEventWriter audit,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        EnsureNotBreakGlass(principal);

        string? generated = null;
        var password = request?.Password;
        if (string.IsNullOrWhiteSpace(password))
        {
            generated = SecureTokens.Create(24);
            password = generated;
        }
        else if (password.Length < 12)
        {
            throw BusinessErrorException.Invalid("weak_break_glass_password", "本地恢复口令不能少于 12 个字符。");
        }

        await breakGlass.RotateAsync(password, principal.GetUserId(), cancellationToken);

        await audit.WriteAsync(
            "platform.breakglass.rotated",
            principal.GetUserId(),
            principal.Identity?.Name,
            "platform",
            "break-glass",
            JsonSerializer.Serialize(new { generated = generated is not null }),
            context.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return Results.Ok(new BreakGlassRotateResponse(generated));
    }

    private static async Task<IResult> DisableAsync(
        ClaimsPrincipal principal,
        BreakGlassService breakGlass,
        AuditEventWriter audit,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        EnsureNotBreakGlass(principal);
        await SetEnabledAsync(breakGlass, false, principal.GetUserId(), cancellationToken);
        await audit.WriteAsync(
            "platform.breakglass.disabled",
            principal.GetUserId(),
            principal.Identity?.Name,
            "platform",
            "break-glass",
            null,
            context.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> EnableAsync(
        ClaimsPrincipal principal,
        BreakGlassService breakGlass,
        AuditEventWriter audit,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        EnsureNotBreakGlass(principal);
        await SetEnabledAsync(breakGlass, true, principal.GetUserId(), cancellationToken);
        await audit.WriteAsync(
            "platform.breakglass.enabled",
            principal.GetUserId(),
            principal.Identity?.Name,
            "platform",
            "break-glass",
            null,
            context.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);
        return Results.NoContent();
    }

    private static async Task SetEnabledAsync(
        BreakGlassService breakGlass,
        bool enabled,
        Guid? actorId,
        CancellationToken cancellationToken)
    {
        try
        {
            await breakGlass.SetEnabledAsync(enabled, actorId, cancellationToken);
        }
        catch (InvalidOperationException)
        {
            throw BusinessErrorException.Conflict("break_glass_not_initialized", "本地恢复口令尚未初始化。");
        }
    }

    private static void EnsureNotBreakGlass(ClaimsPrincipal principal)
    {
        if (principal.HasClaim(CardoDefaults.PanelBreakGlassClaim, "true"))
        {
            throw BusinessErrorException.Forbidden(
                "break_glass_forbidden",
                "break-glass 会话不能管理本地恢复口令，请使用正常登录的管理员。");
        }
    }
}
