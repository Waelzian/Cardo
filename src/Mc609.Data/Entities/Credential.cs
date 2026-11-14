namespace Mc609.Data.Entities;

public static class CredentialTypes
{
    public const string Password = "password";

    /// <summary>TOTP 共享密钥。值经 Data Protection 加密后存储。</summary>
    public const string Totp = "totp";
}

public sealed class Credential
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string Type { get; set; } = CredentialTypes.Password;

    /// <summary>凭据密文。密码为 Argon2id 的 PHC 字符串，TOTP 为加密后的密钥。</summary>
    public string Secret { get; set; } = string.Empty;

    /// <summary>附加状态，TOTP 用于记录最近一次校验通过的步长，防止同一验证码重放。</summary>
    public string? Metadata { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public User? User { get; set; }
}
