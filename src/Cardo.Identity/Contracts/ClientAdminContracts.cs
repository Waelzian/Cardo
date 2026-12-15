namespace Cardo.Identity.Contracts;

public sealed record ClientResourceRef(
    Guid Id,
    string Identifier,
    string DisplayName,
    bool Enabled);

public sealed record ClientScopeRef(
    Guid Id,
    string Name,
    string DisplayName,
    string? Description,
    Guid? ResourceId,
    string? ResourceIdentifier,
    string? ResourceDisplayName,
    bool IsBuiltin);

public sealed record ClientSecretResponse(
    Guid Id,
    string Hint,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? RevokedAt);

public sealed record ClientSummaryResponse(
    Guid Id,
    string ClientId,
    string DisplayName,
    string Type,
    bool Enabled,
    bool IsSystem,
    string ConsentMode,
    bool AllowOfflineAccess,
    IReadOnlyList<string> GrantTypes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record ClientListResponse(
    IReadOnlyList<ClientSummaryResponse> Items,
    int Total,
    int Page,
    int PageSize);

public sealed record ClientDetailResponse(
    ClientSummaryResponse Summary,
    string? Description,
    IReadOnlyList<string> RedirectUris,
    IReadOnlyList<string> PostLogoutRedirectUris,
    IReadOnlyList<ClientSecretResponse> Secrets,
    IReadOnlyList<ClientResourceRef> AllowedResources,
    IReadOnlyList<ClientScopeRef> AllowedScopes,
    int? AccessTokenLifetimeSeconds,
    int? IdTokenLifetimeSeconds,
    int? RefreshTokenLifetimeDays,
    IReadOnlyList<string> Warnings);

public sealed record CreateClientRequest(
    string ClientId,
    string DisplayName,
    string? Description,
    string Type,
    bool Enabled,
    bool IsSystem,
    string ConsentMode,
    bool AllowOfflineAccess,
    string[]? RedirectUris,
    string[]? PostLogoutRedirectUris,
    Guid[]? AllowedResourceIds,
    Guid[]? AllowedScopeIds,
    int? AccessTokenLifetimeSeconds,
    int? IdTokenLifetimeSeconds,
    int? RefreshTokenLifetimeDays);

public sealed record CreateClientResponse(ClientDetailResponse Client, string? ClientSecret);

public sealed record UpdateClientRequest(
    string DisplayName,
    string? Description,
    bool Enabled,
    string ConsentMode,
    bool AllowOfflineAccess,
    string[]? RedirectUris,
    string[]? PostLogoutRedirectUris,
    Guid[]? AllowedResourceIds,
    Guid[]? AllowedScopeIds,
    int? AccessTokenLifetimeSeconds,
    int? IdTokenLifetimeSeconds,
    int? RefreshTokenLifetimeDays);

public sealed record CreateClientSecretResponse(
    Guid Id,
    string Hint,
    string ClientSecret,
    DateTimeOffset CreatedAt);
