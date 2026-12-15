namespace Cardo.Data.Entities;

public static class OneTimeTokenKinds
{
    /// <summary>管理员发出的一次性邀请，用于激活账号并设置初始密码。</summary>
    public const string Invite = "invite";

    /// <summary>自助注册后的邮箱验证链接。</summary>
    public const string EmailVerify = "email_verify";

    /// <summary>已登录用户更换邮箱时，发往新地址的验证链接。</summary>
    public const string EmailChange = "email_change";
}

/// <summary>
/// 一次性令牌。库里只存 SHA-256，明文只出现在链接里。
/// </summary>
public sealed class OneTimeToken
{
    public Guid Id { get; set; }

    /// <summary>用途，取值见 <see cref="OneTimeTokenKinds"/>。</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>令牌明文的 SHA-256（十六进制小写）。</summary>
    public string TokenHash { get; set; } = string.Empty;

    public Guid UserId { get; set; }

    /// <summary>令牌绑定的邮箱，用于校验使用时的账号一致性。</summary>
    public string? Email { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? UsedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public User? User { get; set; }
}
