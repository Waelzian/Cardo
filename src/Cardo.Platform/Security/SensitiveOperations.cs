using Cardo.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;

namespace Cardo.Platform.Security;

public static class SensitiveOperationLevels
{
    /// <summary>要求窗口内最近一次认证包含 TOTP 或 Passkey。</summary>
    public const string Mfa = "mfa";

    /// <summary>要求窗口内最近一次认证验过密码、TOTP 或 Passkey。</summary>
    public const string Reauth = "reauth";

    public static bool IsValid(string level) => level is Mfa or Reauth;
}

/// <summary>端点元数据：声明该端点要求的敏感操作级别。</summary>
/// <param name="Level">mfa 或 reauth。</param>
/// <param name="PlatformOnly">
/// 是否只对持有平台权限的账号生效。管理面端点为 true；
/// 账户自助端点（改密码、绑定因子等）必须为 false，否则普通用户会被直接拒绝。
/// </param>
public sealed record SensitiveOperationMetadata(
    string Level,
    bool PlatformOnly = true,
    bool OnlyWhenEnvironmentRequiresMfa = false);

/// <summary><see cref="CardoDefaults.SensitivePolicy"/> 的标记需求。</summary>
public sealed class SensitiveOperationRequirement : IAuthorizationRequirement;

/// <summary>挂到 AuthorizationFailure 上，供结果处理器输出 reauth_required / mfa_enrollment_required。</summary>
public sealed class SensitiveOperationFailureReason(
    IAuthorizationHandler handler,
    string required,
    string reason,
    int windowSeconds) : AuthorizationFailureReason(handler, reason)
{
    public string Required { get; } = required;

    public string Reason { get; } = reason;

    public int WindowSeconds { get; } = windowSeconds;
}

public static class SensitiveEndpointExtensions
{
    /// <summary>叠加敏感操作策略并标记级别；必须与权限策略同时使用。</summary>
    public static TBuilder RequireSensitiveOperation<TBuilder>(
        this TBuilder builder,
        string level,
        bool platformOnly = true)
        where TBuilder : IEndpointConventionBuilder
    {
        if (!SensitiveOperationLevels.IsValid(level))
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "未知的敏感操作级别。");
        }

        builder.WithMetadata(new SensitiveOperationMetadata(level, platformOnly));
        builder.RequireAuthorization(CardoDefaults.SensitivePolicy);
        return builder;
    }

    /// <summary>仅当当前请求所处环境启用“高危发布需 MFA”治理策略时校验近期 MFA。</summary>
    public static TBuilder RequireEnvironmentMfa<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.WithMetadata(new SensitiveOperationMetadata(
            SensitiveOperationLevels.Mfa,
            PlatformOnly: false,
            OnlyWhenEnvironmentRequiresMfa: true));
        builder.RequireAuthorization(CardoDefaults.SensitivePolicy);
        return builder;
    }
}
