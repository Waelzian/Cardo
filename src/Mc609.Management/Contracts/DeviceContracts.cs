namespace Mc609.Management.Contracts;

public sealed record DeviceActivationDetailsResponse(
    string UserCode,
    string ClientId,
    string ClientName,
    string? ClientDescription,
    string? ResourceIdentifier,
    string? ResourceDisplayName,
    bool Preauthorized,
    bool OfflineAccessRequested,
    bool OfflineAccessGranted,
    IReadOnlyList<ConsentScopeResponse> Scopes);

public sealed record DeviceActivationDecisionRequest(
    string UserCode,
    bool Approve,
    bool AllowOfflineAccess);

public sealed record DeviceActivationDecisionResponse(string Status);
