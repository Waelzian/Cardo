namespace Cardo.ServerControl.Contracts;

public sealed record NodeGrantResponse(
    Guid Id,
    Guid NodeId,
    Guid EnvironmentId,
    string ProjectSlug,
    string ProjectName,
    string EnvironmentSlug,
    string EnvironmentName,
    string EnvironmentTier,
    bool AllowHostNetwork,
    bool AllowProcessApps,
    IReadOnlyList<string> AllowedBindPaths,
    int? MaxDeployments,
    double? MaxCpuCores,
    long? MaxMemoryBytes,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record UpsertNodeGrantRequest(
    bool AllowHostNetwork,
    bool AllowProcessApps,
    IReadOnlyList<string>? AllowedBindPaths,
    int? MaxDeployments,
    double? MaxCpuCores,
    long? MaxMemoryBytes);
