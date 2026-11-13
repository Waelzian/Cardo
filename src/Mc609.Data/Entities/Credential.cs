namespace Mc609.Data.Entities;

public static class CredentialTypes
{
    public const string Password = "password";
}

public sealed class Credential
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string Type { get; set; } = CredentialTypes.Password;

    /// <summary>凭据密文。密码为 Argon2id 的 PHC 字符串。</summary>
    public string Secret { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public User? User { get; set; }
}
