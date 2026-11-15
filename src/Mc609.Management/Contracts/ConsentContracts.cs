namespace Mc609.Management.Contracts;

public sealed record ConsentScopeResponse(
    string Name,
    string DisplayName,
    string? Description,
    bool IsOfflineAccess,
    bool AlreadyGranted);

public sealed record AuthorizationRequestDetailsResponse(
    Guid RequestId,
    string ClientId,
    string ClientName,
    string? ClientDescription,
    string? ResourceIdentifier,
    string? ResourceDisplayName,
    bool Preauthorized,
    bool OfflineAccessRequested,
    bool OfflineAccessGranted,
    IReadOnlyList<ConsentScopeResponse> Scopes);

public sealed record ConsentDecisionRequest(bool Approve, bool AllowOfflineAccess);

public sealed record ConsentDecisionResponse(string RedirectUrl);
