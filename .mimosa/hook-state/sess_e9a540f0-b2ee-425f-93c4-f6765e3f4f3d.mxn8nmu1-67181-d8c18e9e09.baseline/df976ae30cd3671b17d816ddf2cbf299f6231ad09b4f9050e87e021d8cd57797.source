namespace Cardo.Identity.Stores;

/// <summary>会话记录，对应 identity.sessions。由 Dapper 读写，EF 不映射。</summary>
public sealed record SessionRecord(
    Guid Sid,
    Guid Handle,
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
    DateTimeOffset AbsoluteExpiresAt,
    DateTimeOffset? ElevatedAt,
    string? ElevatedMethod,
    DateTimeOffset? RevokedAt);

public static class SessionAuthMethods
{
    public const string Password = "password";

    public const string Passkey = "passkey";
}

/// <summary>step-up 验证使用的因子，取值与 identity.sessions.elevated_method 一致。</summary>
public static class StepUpMethods
{
    public const string Password = AuthenticationMethodReferences.Password;

    public const string Totp = AuthenticationMethodReferences.Totp;

    public const string Passkey = AuthenticationMethodReferences.Passkey;

    public const string Recovery = AuthenticationMethodReferences.Recovery;

    public static bool IsValid(string method) => method is Password or Totp or Passkey or Recovery;
}

public static class AuthenticationMethodReferences
{
    public const string Password = "pwd";

    public const string Totp = "otp";

    public const string Passkey = "fido";

    /// <summary>使用一次性恢复码完成第二因素。</summary>
    public const string Recovery = "recovery";
}
