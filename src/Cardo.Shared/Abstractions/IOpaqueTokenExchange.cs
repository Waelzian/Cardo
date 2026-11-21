namespace Cardo.Shared.Abstractions;

/// <summary>
/// 网关把客户端持有的 opaque 访问令牌换成内部 JWT 的抽象。
/// 实现放在 IdP；网关只依赖该契约，不引用 IdP。
/// </summary>
public interface IOpaqueTokenExchange
{
    Task<OpaqueTokenExchangeResult> ExchangeAsync(
        string rawAccessToken,
        string expectedResourceIdentifier,
        IReadOnlyCollection<string> requiredScopes,
        CancellationToken cancellationToken);
}

public enum OpaqueTokenExchangeStatus
{
    Success,
    InvalidToken,
    InsufficientScope,
}

public sealed record OpaqueTokenExchangeResult(
    OpaqueTokenExchangeStatus Status,
    string? InternalToken,
    DateTimeOffset? InternalTokenExpiresAt,
    IReadOnlyList<string> MissingScopes)
{
    public static OpaqueTokenExchangeResult Invalid()
        => new(OpaqueTokenExchangeStatus.InvalidToken, null, null, []);

    public static OpaqueTokenExchangeResult Insufficient(IReadOnlyList<string> missing)
        => new(OpaqueTokenExchangeStatus.InsufficientScope, null, null, missing);

    public static OpaqueTokenExchangeResult Success(string token, DateTimeOffset expiresAt)
        => new(OpaqueTokenExchangeStatus.Success, token, expiresAt, []);
}
