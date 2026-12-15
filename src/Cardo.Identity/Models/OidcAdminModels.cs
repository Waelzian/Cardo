namespace Cardo.Identity.Models;

public sealed record ClientResourceInfo(
    Guid Id,
    string Identifier,
    string DisplayName,
    bool Enabled);

public sealed record ClientScopeInfo(
    Guid Id,
    string Name,
    string DisplayName,
    string? Description,
    Guid? ResourceId,
    string? ResourceIdentifier,
    string? ResourceDisplayName,
    bool IsBuiltin);

public sealed record ClientSecretInfo(
    Guid Id,
    string Hint,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? RevokedAt);

public sealed record ClientSummary(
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

public sealed record ClientListResult(IReadOnlyList<ClientSummary> Items, int Total);

public sealed record ClientDetail(
    ClientSummary Summary,
    string? Description,
    IReadOnlyList<string> RedirectUris,
    IReadOnlyList<string> PostLogoutRedirectUris,
    IReadOnlyList<ClientSecretInfo> Secrets,
    IReadOnlyList<ClientResourceInfo> AllowedResources,
    IReadOnlyList<ClientScopeInfo> AllowedScopes,
    int? AccessTokenLifetimeSeconds,
    int? IdTokenLifetimeSeconds,
    int? RefreshTokenLifetimeDays,
    IReadOnlyList<string> Warnings);

public sealed record CreateClientInput(
    string ClientId,
    string DisplayName,
    string? Description,
    string Type,
    bool Enabled,
    string ConsentMode,
    bool AllowOfflineAccess,
    IReadOnlyList<string> RedirectUris,
    IReadOnlyList<string> PostLogoutRedirectUris,
    IReadOnlyCollection<Guid> AllowedResourceIds,
    IReadOnlyCollection<Guid> AllowedScopeIds,
    int? AccessTokenLifetimeSeconds,
    int? IdTokenLifetimeSeconds,
    int? RefreshTokenLifetimeDays);

public sealed record UpdateClientInput(
    string DisplayName,
    string? Description,
    bool Enabled,
    string ConsentMode,
    bool AllowOfflineAccess,
    IReadOnlyList<string> RedirectUris,
    IReadOnlyList<string> PostLogoutRedirectUris,
    IReadOnlyCollection<Guid> AllowedResourceIds,
    IReadOnlyCollection<Guid> AllowedScopeIds,
    int? AccessTokenLifetimeSeconds,
    int? IdTokenLifetimeSeconds,
    int? RefreshTokenLifetimeDays);

public sealed record CreatedClientResult(ClientDetail Client, string? ClientSecret);

public sealed record CreatedClientSecret(Guid Id, string Hint, string Plaintext, DateTimeOffset CreatedAt);

public sealed record ScopeInfo(
    Guid Id,
    string Name,
    string DisplayName,
    string? Description,
    bool IsBuiltin,
    Guid? ResourceId,
    int ClientCount,
    DateTimeOffset CreatedAt);

public sealed record ResourceSummary(
    Guid Id,
    string Identifier,
    string DisplayName,
    bool Enabled,
    int ScopeCount,
    int ClientCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record ResourceDetail(
    ResourceSummary Summary,
    string? Description,
    int? AccessTokenLifetimeSeconds,
    bool IncludeEmailClaim,
    bool IncludeGroupsClaim,
    IReadOnlyList<ScopeInfo> Scopes);

public sealed record CreateResourceInput(
    string Identifier,
    string DisplayName,
    string? Description,
    bool Enabled,
    int? AccessTokenLifetimeSeconds,
    bool IncludeEmailClaim,
    bool IncludeGroupsClaim);

public sealed record UpdateResourceInput(
    string DisplayName,
    string? Description,
    bool Enabled,
    int? AccessTokenLifetimeSeconds,
    bool IncludeEmailClaim,
    bool IncludeGroupsClaim);

public sealed record CreateScopeInput(string Name, string DisplayName, string? Description);

public sealed record UpdateScopeInput(string DisplayName, string? Description);

public sealed record SigningKeyInfo(
    string Kid,
    string Algorithm,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset ActivatedAt,
    DateTimeOffset? RetireAt,
    DateTimeOffset? RetiredAt);
