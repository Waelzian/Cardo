namespace Mc609.Data.Entities;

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

    public bool IsEnabled { get; set; } = true;

    /// <summary>平台管理员标记。阶段 2 引入角色体系后由角色分配取代。</summary>
    public bool IsPlatformAdmin { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? LastLoginAt { get; set; }

    public Credential? PasswordCredential { get; set; }
}
