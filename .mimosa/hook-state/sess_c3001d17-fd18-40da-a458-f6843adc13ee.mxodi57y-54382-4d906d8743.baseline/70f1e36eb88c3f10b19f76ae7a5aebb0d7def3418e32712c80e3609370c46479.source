namespace Cardo.Identity.Contracts;

public sealed record ScopeResponse(
    Guid Id,
    string Name,
    string DisplayName,
    string? Description,
    bool IsBuiltin,
    Guid? ResourceId,
    int ClientCount,
    DateTimeOffset CreatedAt);

public sealed record ResourceSummaryResponse(
    Guid Id,
    string Identifier,
    string DisplayName,
    bool Enabled,
    int ScopeCount,
    int ClientCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record ResourceDetailResponse(
    ResourceSummaryResponse Summary,
    string? Description,
    int? AccessTokenLifetimeSeconds,
    bool IncludeEmailClaim,
    bool IncludeGroupsClaim,
    IReadOnlyList<ScopeResponse> Scopes);

public sealed record CreateResourceRequest(
    string Identifier,
    string DisplayName,
    string? Description,
    bool Enabled,
    int? AccessTokenLifetimeSeconds,
    bool IncludeEmailClaim,
    bool IncludeGroupsClaim);

public sealed record UpdateResourceRequest(
    string DisplayName,
    string? Description,
    bool Enabled,
    int? AccessTokenLifetimeSeconds,
    bool IncludeEmailClaim,
    bool IncludeGroupsClaim);

public sealed record CreateScopeRequest(
    string Name,
    string DisplayName,
    string? Description);

public sealed record UpdateScopeRequest(
    string DisplayName,
    string? Description);

public sealed record SigningKeyResponse(
    string Kid,
    string Algorithm,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset ActivatedAt,
    DateTimeOffset? RetireAt,
    DateTimeOffset? RetiredAt);
