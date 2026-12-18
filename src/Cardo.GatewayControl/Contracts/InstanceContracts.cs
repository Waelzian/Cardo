namespace Cardo.GatewayControl.Contracts;

public sealed record GatewayEndpointInput(
    string Role,
    string Scheme,
    string Host,
    int Port,
    string? Path,
    string? Scope,
    bool? TlsVerify,
    bool? Enabled);

public sealed record GatewayEndpointResponse(
    Guid Id,
    string Role,
    string Scheme,
    string Host,
    int Port,
    string Path,
    string Scope,
    string Source,
    bool TlsVerify,
    bool Enabled);

public sealed record GatewayInstanceInput(
    string Name,
    string? Role,
    bool? Enabled,
    string? AgentMode,
    string? RuntimeProvider,
    string? RuntimeResourceRef,
    int? StreamPortRangeStart,
    int? StreamPortRangeEnd,
    IReadOnlyList<GatewayEndpointInput>? Endpoints,
    bool? ClearStreamPortRange = null);

public sealed record GatewayInstanceResponse(
    Guid Id,
    Guid DeploymentId,
    string Name,
    string Role,
    bool Enabled,
    string AgentMode,
    Guid? AgentId,
    Guid? HostNodeId,
    string? RuntimeProvider,
    string? RuntimeResourceRef,
    string? RuntimeConfigHash,
    string? RuntimeValidationError,
    string? StreamPortRangeSource,
    string RuntimeLimits,
    string ObservedPortMappings,
    int? StreamPortRangeStart,
    int? StreamPortRangeEnd,
    string? ApisixVersion,
    string LastHealthStatus,
    string? LastHealthError,
    DateTimeOffset? LastHealthAt,
    DateTimeOffset? ObservedAt,
    IReadOnlyList<GatewayEndpointResponse> Endpoints);

public sealed record GatewayInstanceListResponse(
    Guid DeploymentId,
    IReadOnlyList<GatewayInstanceResponse> Items);

/// <summary>绑定实例的一次性入网命令；token 只在本次响应返回。</summary>
public sealed record GatewayInstanceEnrollmentCommand(
    string Command,
    string Token,
    DateTimeOffset ExpiresAt,
    string PanelUrl,
    string ServerCertificateSha256);
