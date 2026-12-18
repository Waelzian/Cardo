namespace Cardo.GatewayControl.Contracts;

public sealed record GatewayGrantResponse(
    Guid Id,
    Guid DeploymentId,
    Guid EnvironmentId,
    string ProjectSlug,
    string ProjectName,
    string EnvironmentSlug,
    string EnvironmentName,
    string EnvironmentTier,
    IReadOnlyList<string> AllowedHostnames,
    IReadOnlyList<string> AllowedPathPrefixes,
    bool AllowStreamRoutes,
    bool AllowNativeResources,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record UpsertGatewayGrantRequest(
    IReadOnlyList<string> AllowedHostnames,
    IReadOnlyList<string>? AllowedPathPrefixes,
    bool AllowStreamRoutes,
    bool AllowNativeResources);
