namespace Mc609.Management.Contracts;

public sealed record SigningKeyResponse(
    string Kid,
    string Algorithm,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset ActivatedAt,
    DateTimeOffset? RetireAt,
    DateTimeOffset? RetiredAt);

public sealed record OidcSettingsResponse(
    int AccessTokenLifetimeSeconds,
    int IdTokenLifetimeSeconds,
    int RefreshTokenLifetimeDays,
    int AuthorizationCodeLifetimeSeconds,
    int DeviceCodeLifetimeSeconds,
    int DevicePollIntervalSeconds,
    int InternalTokenLifetimeSeconds,
    int InternalTokenGroupsLimit,
    int MaxAccessTokenLifetimeSeconds,
    int MaxIdTokenLifetimeSeconds,
    int MaxRefreshTokenLifetimeDays);

public sealed record UpdateOidcSettingsRequest(
    int AccessTokenLifetimeSeconds,
    int IdTokenLifetimeSeconds,
    int RefreshTokenLifetimeDays,
    int AuthorizationCodeLifetimeSeconds,
    int DeviceCodeLifetimeSeconds,
    int DevicePollIntervalSeconds,
    int InternalTokenLifetimeSeconds,
    int InternalTokenGroupsLimit);
