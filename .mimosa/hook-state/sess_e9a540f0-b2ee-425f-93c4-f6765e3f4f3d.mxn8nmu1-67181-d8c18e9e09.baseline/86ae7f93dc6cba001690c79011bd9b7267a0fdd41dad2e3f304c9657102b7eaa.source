namespace Cardo.Host.PanelAuth;

public sealed record BreakGlassLoginRequest(string Password);

public sealed record BreakGlassLoginResponse(
    Guid UserId,
    string UserName,
    string DisplayName,
    DateTimeOffset ExpiresAt);

public sealed record PanelSessionResponse(
    Guid UserId,
    string UserName,
    string DisplayName,
    string? Email,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<string> Roles,
    DateTimeOffset AuthTime,
    DateTimeOffset? ElevatedAt,
    bool BreakGlass,
    string IdpIssuer);

public sealed record PanelConfigResponse(
    string IdpIssuer,
    bool BreakGlassEnabled,
    string PlatformName);

public sealed record LogoutResponse(string EndSessionUrl);
