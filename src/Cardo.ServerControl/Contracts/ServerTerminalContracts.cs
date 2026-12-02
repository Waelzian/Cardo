namespace Cardo.ServerControl.Contracts;

public sealed record CreateTerminalSessionRequest(string? Shell, int? Cols, int? Rows);

public sealed record TerminalSessionResponse(
    Guid Id,
    Guid ServerId,
    string Shell,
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
