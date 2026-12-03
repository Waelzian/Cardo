namespace Cardo.Data.Entities;

public static class LoginChallengePurposes
{
    /// <summary>密码与 Passkey 已通过，等待第二因素验证。</summary>
    public const string MfaVerify = "mfa_verify";

    /// <summary>策略要求 MFA 但账号没有可用因子，等待绑定。</summary>
    public const string MfaEnrollment = "mfa_enrollment";

    public static bool IsValid(string purpose) => purpose is MfaVerify or MfaEnrollment;
}

/// <summary>
/// 登录中间态。持久化到数据库，使挑战尝试次数在进程重启后仍然有效；
/// 只保存 challenge cookie 的 SHA-256，不保存明文令牌。
/// </summary>
public sealed class LoginChallenge
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    /// <summary>取值见 <see cref="LoginChallengePurposes"/>。</summary>
    public string Purpose { get; set; } = LoginChallengePurposes.MfaVerify;

    /// <summary>发挑战前的认证方式：password / passkey。</summary>
    public string AuthMethod { get; set; } = string.Empty;

    /// <summary>发挑战前的认证方法引用；通过第二因素后追加。</summary>
    public string[] Amr { get; set; } = [];

    public string? Ip { get; set; }

    /// <summary>challenge cookie 中随机令牌的 SHA-256。</summary>
    public string CookieHash { get; set; } = string.Empty;

    public int Attempts { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }
}
