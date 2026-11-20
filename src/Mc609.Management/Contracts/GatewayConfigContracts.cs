namespace Mc609.Management.Contracts;

public sealed record GatewayApplyResponse(
    long Version,
    string Status,
    DateTimeOffset? AppliedAt,
    string? Error);

public sealed record GatewayDeleteResponse(int CascadedRoutes);

public sealed record GatewayConfigStatusResponse(
    long DesiredVersion,
    long AppliedVersion,
    string Status,
    DateTimeOffset? AppliedAt,
    string? LastError);
