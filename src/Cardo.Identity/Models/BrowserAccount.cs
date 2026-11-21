using Cardo.Data.Entities;

namespace Cardo.Identity.Models;

/// <summary>浏览器账号 jar 中的一个有效账号，仅用于管理面组装响应。</summary>
public sealed record BrowserAccount(
    Guid UserId,
    string UserName,
    string DisplayName,
    DateTimeOffset ExpiresAt,
    bool IsPlatformAdmin,
    bool IsCurrent);

public enum AccountActivationStatus
{
    Activated,
    RequiresReauth,
    NotFound,
}

public sealed record AccountActivationResult(AccountActivationStatus Status, User? User);

/// <summary>移除或退出账号后的结果；<paramref name="ActiveUser"/> 为空表示浏览器已无活动会话。</summary>
public sealed record AccountRemovalResult(bool Found, User? ActiveUser);
