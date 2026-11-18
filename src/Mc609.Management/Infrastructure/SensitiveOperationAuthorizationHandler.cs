using System.Security.Claims;
using System.Text.Json;
using Mc609.IdP.Services;
using Mc609.IdP.Stores;
using Mc609.Platform;
using Mc609.Shared;
using Mc609.Shared.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace Mc609.Management.Infrastructure;

/// <summary>
/// 敏感操作判定：新鲜度（auth_time / elevated_at 取较晚者） × 强度（最近一次认证因子）。
/// 失败时把原因写入 AuthorizationFailure，由结果处理器转换成约定的 JSON。
/// </summary>
public sealed class SensitiveOperationAuthorizationHandler(
    PlatformSettingsStore settingsStore,
    UserService users,
    AuditLogWriter audit,
    IClock clock)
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
        if (metadata is null)
        {
            context.Succeed(requirement);
            return;
        }

        var principal = context.User;
        var userId = ReadGuid(principal, ClaimTypes.NameIdentifier);
        var sid = ReadGuid(principal, Mc609Defaults.SessionIdClaim);
        if (userId is null || sid is null)
        {
            context.Fail();
            return;
        }

        // 没有任何平台权限的账号不应被引导去做再认证；交给权限策略返回普通 403。
        if (!principal.HasClaim(claim => claim.Type == Mc609Defaults.PermissionClaim))
        {
            context.Fail();
            return;
        }

        var snapshot = await settingsStore.GetAsync(httpContext.RequestAborted);
        var window = snapshot.Security.Session.StepUpWindow;
        var now = clock.UtcNow;

        var authTime = ReadUnixTime(principal, Mc609Defaults.AuthTimeClaim) ?? now;
        var elevatedAt = ReadUnixTime(principal, Mc609Defaults.ElevatedAtClaim);
        var recentAt = elevatedAt is { } elevated && elevated > authTime ? elevated : authTime;
        var method = elevatedAt is { } value && value >= authTime
            ? principal.FindFirstValue(Mc609Defaults.ElevatedMethodClaim) ?? string.Empty
            : DeriveLoginMethod(principal);

        var withinWindow = now - recentAt <= window;
        var strongEnough = metadata.Level == SensitiveOperationLevels.Mfa
            ? method is AuthenticationMethodReferences.Totp or AuthenticationMethodReferences.Passkey
            : method is AuthenticationMethodReferences.Password or AuthenticationMethodReferences.Passkey;

        if (withinWindow && strongEnough)
        {
            if (MarkAudited(httpContext, metadata.Level))
            {
                await WriteAuditAsync(
                    "auth.sensitive.allowed",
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

        var hasFactors = await users.HasTotpAsync(userId.Value, httpContext.RequestAborted)
                         || await users.HasPasskeyAsync(userId.Value, httpContext.RequestAborted);

        var reason = metadata.Level == SensitiveOperationLevels.Mfa && !hasFactors
            ? "mfa_enrollment_required"
            : "reauth_required";

        if (MarkAudited(httpContext, metadata.Level))
        {
            await WriteAuditAsync(
                "auth.sensitive.denied",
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

    /// <summary>同一请求可能因多个授权策略被评估多次，审计只写一条。</summary>
    private static bool MarkAudited(HttpContext httpContext, string level)
    {
        var key = $"mc609.sensitive.audited:{level}";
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
            "session",
            httpContext.User.FindFirstValue(Mc609Defaults.SessionIdClaim),
            detail,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            httpContext.RequestAborted);
    }

    /// <summary>
    /// 登录时的强度取 amr 中最强因子：Passkey → fido，TOTP → otp，
    /// 否则按密码会话记为 pwd。
    /// </summary>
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

        return AuthenticationMethodReferences.Password;
    }

    private static Guid? ReadGuid(ClaimsPrincipal principal, string claimType)
        => Guid.TryParse(principal.FindFirstValue(claimType), out var value) ? value : null;

    private static DateTimeOffset? ReadUnixTime(ClaimsPrincipal principal, string claimType)
        => long.TryParse(principal.FindFirstValue(claimType), out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;
}
