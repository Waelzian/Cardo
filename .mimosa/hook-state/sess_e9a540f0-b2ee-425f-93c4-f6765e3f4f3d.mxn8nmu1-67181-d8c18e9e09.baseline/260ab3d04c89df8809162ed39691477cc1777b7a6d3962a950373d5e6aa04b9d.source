namespace Cardo.Identity.Stores;

public static class AuthorizationRequestStatuses
{
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Denied = "denied";
    public const string Consumed = "consumed";
    public const string Expired = "expired";
}

/// <summary>交互式授权请求。URL 只携带 request_id，浏览器 nonce 存在 HttpOnly Cookie。</summary>
public sealed record AuthorizationRequestRecord(
    Guid RequestId,
    Guid ClientDbId,
    string ClientId,
    Guid? UserId,
    Guid? Sid,
    string RedirectUri,
    string RequestedScope,
    string? GrantedScope,
    string? ResourceIdentifier,
    string? State,
    string? Nonce,
    string? CodeChallenge,
    string? CodeChallengeMethod,
    string? Prompt,
    int? MaxAge,
    string BrowserNonce,
    string Status,
    bool OfflineAccessGranted,
    DateTimeOffset? AuthTime,
    IReadOnlyList<string> Amr,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? ConsumedAt);
