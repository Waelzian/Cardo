namespace Cardo.Identity.Stores;

/// <summary>认证热路径需要的最小用户快照，随会话/令牌查询一次取回。</summary>
public sealed record AuthUserRecord(
    Guid Id,
    string UserName,
    string DisplayName,
    string? Email,
    string Status,
    bool? MfaRequired,
    bool EmailVerified,
    DateTimeOffset UpdatedAt);

/// <summary>会话认证一次查询返回的会话、用户与因子存在性。</summary>
public sealed record SessionAuthorizationRecord(
    SessionRecord Session,
    AuthUserRecord? User,
    bool HasTotp,
    bool HasPasskey);

/// <summary>access token 认证一次查询返回的令牌、会话、用户与因子存在性。</summary>
public sealed record AccessTokenAuthorizationRecord(
    AccessTokenRecord Token,
    SessionRecord? Session,
    AuthUserRecord? User,
    bool HasTotp,
    bool HasPasskey);
