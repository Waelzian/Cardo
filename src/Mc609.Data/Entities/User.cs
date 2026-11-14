namespace Mc609.Data.Entities;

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

    /// <summary>平台管理员标记。阶段 2 引入角色体系后由角色分配取代。</summary>
    public bool IsPlatformAdmin { get; set; }

    /// <summary>是否强制多因素认证。null 表示跟随平台策略。</summary>
    public bool? MfaRequired { get; set; }

    public int FailedLoginCount { get; set; }

    public DateTimeOffset? LockedUntil { get; set; }

    public DateTimeOffset? EmailVerifiedAt { get; set; }

    public DateTimeOffset? ActivatedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? LastLoginAt { get; set; }

    public ICollection<Credential> Credentials { get; set; } = [];

    public ICollection<Passkey> Passkeys { get; set; } = [];

    public ICollection<GroupMember> GroupMembers { get; set; } = [];
}
