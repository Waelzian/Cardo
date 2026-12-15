namespace Cardo.Data.Entities;

/// <summary>
/// 控制面板 BFF 会话。浏览器只持有随机会话 ID；access/refresh/id token 由
/// Data Protection 加密后存库，IdP 会话 Cookie 不跨 origin 发送。
/// </summary>
public sealed class PanelSession
{
    public string Sid { get; set; } = string.Empty;

    public Guid UserId { get; set; }

    public string UserName { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string? Email { get; set; }

    public string AccessTokenProtected { get; set; } = string.Empty;

    public string? RefreshTokenProtected { get; set; }

    public string? IdTokenProtected { get; set; }

    public string Scope { get; set; } = string.Empty;

    public DateTimeOffset AccessTokenExpiresAt { get; set; }

    public DateTimeOffset? RefreshTokenExpiresAt { get; set; }

    public DateTimeOffset AuthTime { get; set; }

    public DateTimeOffset? ElevatedAt { get; set; }

    /// <summary>amr JSON 数组，例如 ["pwd","otp"]。</summary>
    public string? Amr { get; set; }

    public bool BreakGlass { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset LastSeenAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset AbsoluteExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }
}

/// <summary>本地 break-glass 口令。单行记录，与 IdP 解耦，IdP 不可用时仍可进入控制面。</summary>
public sealed class BreakGlassCredential
{
    public int Id { get; set; }

    public string PasswordHash { get; set; } = string.Empty;

    public bool Enabled { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? UpdatedBy { get; set; }
}
