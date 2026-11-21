namespace Cardo.Identity.Stores;

public static class AccessTokenSources
{
    public const string AuthorizationCode = "authorization_code";
    public const string RefreshToken = "refresh_token";
    public const string ClientCredentials = "client_credentials";
    public const string DeviceCode = "device_code";
    public const string TokenExchange = "token_exchange";
}

public sealed record AccessTokenRecord(
    Guid Id,
    string TokenHash,
    string ClientId,
    Guid? UserId,
    Guid? Sid,
    string ResourceIdentifier,
    string Scope,
    string Source,
    Guid? FamilyId,
    Guid? AuthorizationCodeId,
    Guid? ParentTokenId,
    DateTimeOffset? AuthTime,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? RevokedAt);
