namespace Cardo.Data.Entities;

public static class UserStatuses
{
    /// <summary>已建立账号但尚未激活（邀请未接受、邮箱未验证）。</summary>
    public const string Pending = "pending";

    public const string Active = "active";

    public const string Disabled = "disabled";

    public static bool IsValid(string status)
        => status is Pending or Active or Disabled;
}

public sealed class User
{
    public Guid Id { get; set; }

    /// <summary>登录名，保留用户输入的原始大小写。</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>大写归一化后的登录名，唯一索引建立在此列上。</summary>
    public string NormalizedUserName { get; set; } = string.Empty;

    public string? Email { get; set; }

    public string? NormalizedEmail { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    /// <summary>账号状态，取值见 <see cref="UserStatuses"/>。</summary>
    public string Status { get; set; } = UserStatuses.Pending;

    /// <summary>是否强制多因素认证。null 表示跟随平台策略。</summary>
    public bool? MfaRequired { get; set; }

    public int FailedLoginCount { get; set; }

    public DateTimeOffset? LockedUntil { get; set; }

    /// <summary>最近窗口内连续 MFA 失败次数，成功后清零。</summary>
    public int MfaFailedCount { get; set; }

    /// <summary>MFA 锁定截止时间；锁定期间即使密码正确也拒绝登录。</summary>
    public DateTimeOffset? MfaLockedUntil { get; set; }

    public DateTimeOffset? EmailVerifiedAt { get; set; }

    public DateTimeOffset? ActivatedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? LastLoginAt { get; set; }

    public ICollection<Credential> Credentials { get; set; } = [];

    public ICollection<Passkey> Passkeys { get; set; } = [];

    public ICollection<GroupMember> GroupMembers { get; set; } = [];
}
