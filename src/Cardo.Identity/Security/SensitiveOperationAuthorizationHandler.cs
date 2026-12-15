using System.Security.Claims;
using Cardo.Identity.Settings;
using System.Text.Json;
using Cardo.Identity.Services;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Platform.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace Cardo.Identity.Security;

/// <summary>
/// 敏感操作判定：新鲜度（auth_time / elevated_at 取较晚者） × 强度（最近一次认证因子）。
/// 失败时把原因写入 AuthorizationFailure，由 Host 的结果处理器转换成约定的 JSON。
/// </summary>
public sealed class SensitiveOperationAuthorizationHandler(
    IdpSettingsStore settingsStore,
    UserService users,
    IdpAuditEventWriter audit,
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
        var sid = ReadGuid(principal, CardoDefaults.SessionIdClaim);
        if (userId is null || sid is null)
        {
            context.Fail();
            return;
        }

        // 管理面端点只对持有平台权限的账号做再认证引导；账户自助端点不受此限制。
        if (metadata.PlatformOnly
            && !principal.HasClaim(claim => claim.Type == CardoDefaults.PermissionClaim))
        {
            context.Fail();
            return;
        }

        var snapshot = await settingsStore.GetAsync(httpContext.RequestAborted);
        var window = snapshot.Security.Session.StepUpWindow;
        var now = clock.UtcNow;

        var authTime = ReadUnixTime(principal, CardoDefaults.AuthTimeClaim) ?? now;
        var elevatedAt = ReadUnixTime(principal, CardoDefaults.ElevatedAtClaim);
        var recentAt = elevatedAt is { } elevated && elevated > authTime ? elevated : authTime;
        var method = elevatedAt is { } value && value >= authTime
            ? principal.FindFirstValue(CardoDefaults.ElevatedMethodClaim) ?? string.Empty
            : DeriveLoginMethod(principal);

        var withinWindow = now - recentAt <= window;

        // 有效 MFA 强度按当前设置统一计算：PasskeySatisfiesMfa=false 时 Passkey 不计入；
        // 恢复码始终视为有效第二因素。mfa 级只接受有效第二因素，reauth 级另接受密码。
        var strengthMethods = MfaPolicy.StrengthMethods(
            principal.FindAll("amr").Select(claim => claim.Value).ToList(),
            principal.FindFirstValue(CardoDefaults.ElevatedMethodClaim),
            snapshot.Security.Mfa).ToHashSet(StringComparer.Ordinal);

        var strongEnough = metadata.Level == SensitiveOperationLevels.Mfa
            ? strengthMethods.Contains(method)
            : method == AuthenticationMethodReferences.Password || strengthMethods.Contains(method);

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

        var availability = MfaPolicy.CheckAvailability(
            await users.HasTotpAsync(userId.Value, httpContext.RequestAborted),
            await users.HasMfaEligiblePasskeyAsync(userId.Value, httpContext.RequestAborted),
            snapshot.Security.Mfa);
        var hasFactors = MfaPolicy.Satisfies(availability);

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
        var key = $"cardo.sensitive.audited:{level}";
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
            httpContext.User.FindFirstValue(CardoDefaults.SessionHandleClaim),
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

        if (amr.Contains(AuthenticationMethodReferences.Recovery))
        {
            return AuthenticationMethodReferences.Recovery;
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
