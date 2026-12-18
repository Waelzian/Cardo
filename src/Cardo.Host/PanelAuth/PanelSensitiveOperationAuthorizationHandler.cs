using Cardo.Identity.Stores;
using System.Security.Claims;
using System.Text.Json;
using Cardo.Platform;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace Cardo.Host.PanelAuth;

/// <summary>
/// 面板敏感操作判定：使用 IdP introspection 提供的 auth_time/elevated_at/amr 与窗口，
/// 不在控制面重复读取身份库。失败原因写入 AuthorizationFailure，由结果处理器输出约定 JSON。
/// </summary>
public sealed class PanelSensitiveOperationAuthorizationHandler(
    IEnvironmentContext envContext,
    IClock clock,
    AuditEventWriter audit)
    : AuthorizationHandler<SensitiveOperationRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        SensitiveOperationRequirement requirement)
    {
        if (context.Resource is not HttpContext httpContext)
        {
            context.Fail();
            return;
        }

        var metadata = httpContext.GetEndpoint()?.Metadata.GetMetadata<SensitiveOperationMetadata>();
        if (metadata is null
            || (metadata.OnlyWhenEnvironmentRequiresMfa
                && !(envContext.IsResolved && envContext.RequireMfaForRelease)))
        {
            context.Succeed(requirement);
            return;
        }

        var principal = context.User;
        var userId = ReadGuid(principal, ClaimTypes.NameIdentifier);
        if (userId is null)
        {
            context.Fail();
            return;
        }

        if (metadata.PlatformOnly
            && !principal.HasClaim(claim => claim.Type == CardoDefaults.PermissionClaim))
        {
            context.Fail();
            return;
        }

        var windowSeconds = ReadInt(principal, CardoDefaults.StepUpWindowClaim) ?? 900;
        var window = TimeSpan.FromSeconds(Math.Clamp(windowSeconds, 60, 3600));
        var now = clock.UtcNow;

        var authTime = ReadUnixTime(principal, CardoDefaults.AuthTimeClaim) ?? now;
        var elevatedAt = ReadUnixTime(principal, CardoDefaults.ElevatedAtClaim);
        var recentAt = elevatedAt is { } elevated && elevated > authTime ? elevated : authTime;
        var method = elevatedAt is { } value && value >= authTime
            ? principal.FindFirstValue(CardoDefaults.ElevatedMethodClaim) ?? string.Empty
            : DeriveLoginMethod(principal);

        var withinWindow = now - recentAt <= window;

        // 有效 MFA 强度方法由 IdP 按当前设置计算（PasskeySatisfiesMfa 等），
        // Host 不再自行推断 Passkey 强度。
        var mfaStrengthMethods = principal
            .FindAll(CardoDefaults.MfaStrengthClaim)
            .Select(claim => claim.Value)
            .ToHashSet(StringComparer.Ordinal);

        var strongEnough = metadata.Level == SensitiveOperationLevels.Mfa
            ? mfaStrengthMethods.Contains(method)
            : method == AuthenticationMethodReferences.Password || mfaStrengthMethods.Contains(method);

        if (withinWindow && strongEnough)
        {
            if (MarkAudited(httpContext, metadata.Level))
            {
                await WriteAuditAsync(
                    "panel.sensitive.allowed",
                    userId.Value,
                    principal.Identity?.Name,
                    httpContext,
                    metadata.Level,
                    method,
                    withinWindow,
                    "ok");
            }

            context.Succeed(requirement);
            return;
        }

        var hasFactors = principal.HasClaim(CardoDefaults.MfaAvailableClaim, "true");
        var reason = metadata.Level == SensitiveOperationLevels.Mfa && !hasFactors
            ? "mfa_enrollment_required"
            : "reauth_required";

        if (MarkAudited(httpContext, metadata.Level))
        {
            await WriteAuditAsync(
                "panel.sensitive.denied",
                userId.Value,
                principal.Identity?.Name,
                httpContext,
                metadata.Level,
                method,
                withinWindow,
                reason);
        }

        context.Fail(new SensitiveOperationFailureReason(
            this,
            metadata.Level,
            reason,
            (int)Math.Round(window.TotalSeconds)));
    }

    private static bool MarkAudited(HttpContext httpContext, string level)
    {
        var key = $"cardo.panel.sensitive.audited:{level}";
        if (httpContext.Items.ContainsKey(key))
        {
            return false;
        }

        httpContext.Items[key] = true;
        return true;
    }

    private async Task WriteAuditAsync(
        string action,
        Guid userId,
        string? userName,
        HttpContext httpContext,
        string level,
        string method,
        bool withinWindow,
        string reason)
    {
        var detail = JsonSerializer.Serialize(new
        {
            level,
            method,
            within_window = withinWindow,
            reason,
            path = httpContext.Request.Path.Value,
        });

        await audit.WriteAsync(
            action,
            userId,
            userName,
            "panel_session",
            httpContext.User.FindFirstValue(CardoDefaults.SessionIdClaim),
            detail,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            httpContext.RequestAborted);
    }

    private static string DeriveLoginMethod(ClaimsPrincipal principal)
    {
        var amr = principal.FindAll("amr").Select(x => x.Value).ToHashSet(StringComparer.Ordinal);

        if (amr.Contains(AuthenticationMethodReferences.Passkey))
        {
            return AuthenticationMethodReferences.Passkey;
        }

        if (amr.Contains(AuthenticationMethodReferences.Totp))
        {
            return AuthenticationMethodReferences.Totp;
        }

        if (amr.Contains(AuthenticationMethodReferences.Recovery))
        {
            return AuthenticationMethodReferences.Recovery;
        }

        return AuthenticationMethodReferences.Password;
    }

    private static Guid? ReadGuid(ClaimsPrincipal principal, string claimType)
        => Guid.TryParse(principal.FindFirstValue(claimType), out var value) ? value : null;

    private static int? ReadInt(ClaimsPrincipal principal, string claimType)
        => int.TryParse(principal.FindFirstValue(claimType), out var value) ? value : null;

    private static DateTimeOffset? ReadUnixTime(ClaimsPrincipal principal, string claimType)
        => long.TryParse(principal.FindFirstValue(claimType), out var value)
            ? DateTimeOffset.FromUnixTimeSeconds(value)
            : null;
}
