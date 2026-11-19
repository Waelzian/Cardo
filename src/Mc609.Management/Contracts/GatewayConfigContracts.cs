namespace Mc609.Management.Contracts;

/// <summary>写操作统一返回 value + apply；apply 只表示是否已通过 YARP 确认生效。</summary>
public sealed record GatewaySaveResponse<T>(T Value, GatewayApplyResponse Apply);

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
