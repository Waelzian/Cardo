namespace Mc609.IdP.Stores;

/// <summary>会话记录，对应 identity.sessions。由 Dapper 读写，EF 不映射。</summary>
public sealed record SessionRecord(
    Guid Sid,
    Guid UserId,
    string? Ip,
    string? UserAgent,
    string? Device,
    string? Browser,
    string? Os,
    string AuthMethod,
    IReadOnlyList<string> Amr,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastSeenAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? RevokedAt);

public static class SessionAuthMethods
{
    public const string Password = "password";

    public const string Passkey = "passkey";
}

public static class AuthenticationMethodReferences
{
    public const string Password = "pwd";

    public const string Totp = "otp";

    public const string Passkey = "fido";
}
