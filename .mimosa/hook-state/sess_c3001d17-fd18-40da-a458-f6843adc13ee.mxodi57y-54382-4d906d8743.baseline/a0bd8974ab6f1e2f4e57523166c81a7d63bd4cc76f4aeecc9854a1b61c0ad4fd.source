namespace Cardo.GatewayControl.Contracts;

/// <summary>网关代理 gRPC 会话握手结果。</summary>
public sealed record GatewaySessionOpenResult(
    string SessionId,
    int ProtocolVersion,
    int HeartbeatSeconds,
    long DesiredConfigRevision,
    IReadOnlyList<string> Features,
    string AgentStatus,
    DateTimeOffset ServerTime);

/// <summary>网关代理心跳与运行时观测。</summary>
public sealed record GatewayHeartbeatUpdate(
    string? RuntimeManifest,
    string? ConfigHash,
    string? LastErrorCode,
    string? LastErrorMessage,
    DateTimeOffset? LastErrorAt,
    long ConfigRevision);

public sealed record GatewayHeartbeatResult(
    DateTimeOffset ServerTime,
    int PendingCommands,
    long DesiredConfigRevision,
    bool Draining);

public sealed record GatewayAgentEventInput(
    string EventId,
    string Code,
    string Message,
    DateTimeOffset At);
