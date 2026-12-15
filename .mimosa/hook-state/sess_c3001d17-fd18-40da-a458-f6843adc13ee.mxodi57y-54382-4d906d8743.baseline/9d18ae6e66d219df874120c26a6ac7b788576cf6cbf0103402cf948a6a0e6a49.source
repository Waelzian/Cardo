namespace Cardo.ServerControl.Contracts;

/// <summary>终端会话创建参数；ContainerId 非空表示在容器内执行终端。</summary>
public sealed record CreateTerminalSessionRequest(
    string? Shell,
    int? Cols,
    int? Rows,
    string? ContainerId = null,
    string? User = null);

public sealed record TerminalSessionResponse(
    Guid Id,
    Guid ServerId,
    string Shell,
    string? ContainerId,
    string? ContainerUser,
    string Status,
    int Cols,
    int Rows,
    Guid? OpenedByUserId,
    string? OpenedByName,
    DateTimeOffset OpenedAt,
    DateTimeOffset? EndedAt,
    long BytesRecorded,
    string? RecordingSha256,
    string? LastError,
    string? CloseReason);

public sealed record TerminalSessionListResponse(
    IReadOnlyList<TerminalSessionResponse> Items,
    string? NextCursor);

public sealed record TerminalTicketResponse(
    Guid SessionId,
    string WebSocketUrl,
    string Ticket,
    DateTimeOffset ExpiresAt);
