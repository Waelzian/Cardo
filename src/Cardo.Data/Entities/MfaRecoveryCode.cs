namespace Cardo.Data.Entities;

/// <summary>
/// 一次性 MFA 恢复码。明文只在生成响应中出现一次，库里只保留 Argon2id 哈希。
/// 使用后记录 used_at，保留行用于审计与剩余数量统计。
/// </summary>
public sealed class MfaRecoveryCode
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    /// <summary>Argon2id PHC 字符串。</summary>
    public string CodeHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? UsedAt { get; set; }
}
