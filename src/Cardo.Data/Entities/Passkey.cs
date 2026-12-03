namespace Cardo.Data.Entities;

/// <summary>
/// Passkey（WebAuthn 凭据）。一个用户可有多把，因此独立成表，
/// 不能复用 <c>credentials</c>（其唯一索引是 <c>(user_id, type)</c>）。
/// </summary>
public sealed class Passkey
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    /// <summary>WebAuthn credential id，全局唯一。</summary>
    public byte[] CredentialId { get; set; } = [];

    public byte[] PublicKey { get; set; } = [];

    public long SignCount { get; set; }

    /// <summary>认证器报告的可传输方式，逗号分隔。</summary>
    public string? Transports { get; set; }

    public Guid Aaguid { get; set; }

    /// <summary>用户可见的凭据名称，例如"MacBook Touch ID"。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>是否为可发现凭据（resident key），决定能否无用户名登录。</summary>
    public bool IsDiscoverable { get; set; }

    /// <summary>
    /// 是否可作为 MFA 因子。只有以 UV=required 注册的凭据才计入；
    /// 存量 Preferred 凭据保留可用但需重新注册才能满足 MFA。
    /// </summary>
    public bool MfaEligible { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? LastUsedAt { get; set; }

    public User? User { get; set; }
}
