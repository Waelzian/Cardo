namespace Cardo.Identity.Stores;

public sealed record RefreshTokenRecord(
    Guid Id,
    string TokenHash,
    Guid FamilyId,
    string ClientId,
    Guid UserId,
    Guid Sid,
    string ResourceIdentifier,
    string Scope,
    string? Nonce,
    DateTimeOffset AuthTime,
    IReadOnlyList<string> Amr,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? UsedAt,
    Guid? RotatedTo,
    DateTimeOffset? RevokedAt,
    DateTimeOffset? ReuseDetectedAt);

public sealed record RefreshTokenRotation(
    RefreshTokenRecord? Record,
    bool Replay,
    bool Exists,
    DateTimeOffset? UsedAt);
