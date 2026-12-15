namespace Cardo.Identity.Stores;

public sealed record AuthorizationCodeRecord(
    Guid Id,
    string CodeHash,
    string ClientId,
    Guid UserId,
    Guid Sid,
    string RedirectUri,
    string Scope,
    string? ResourceIdentifier,
    string? Nonce,
    string CodeChallenge,
    string CodeChallengeMethod,
    bool OfflineAccessGranted,
    DateTimeOffset AuthTime,
    IReadOnlyList<string> Amr,
    Guid FamilyId,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? UsedAt);

public sealed record AuthorizationCodeRedemption(
    AuthorizationCodeRecord? Record,
    bool Replay,
    bool Exists);
