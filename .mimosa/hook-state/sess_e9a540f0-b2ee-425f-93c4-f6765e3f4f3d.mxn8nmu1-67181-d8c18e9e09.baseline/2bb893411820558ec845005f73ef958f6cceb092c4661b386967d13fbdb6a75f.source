namespace Cardo.ServerControl.Contracts;

public sealed record AgentReleaseResponse(
    Guid Id,
    string Version,
    string Platform,
    string Arch,
    string Sha256,
    long SizeBytes,
    string FileName,
    string? CreatedByName,
    DateTimeOffset CreatedAt);

public sealed record AgentUpdateJobRequest(
    Guid ReleaseId,
    string ScopeMode,
    string? ScopeValue,
    IReadOnlyList<Guid>? ServerIds);

public sealed record AgentUpdateTargetResponse(
    Guid ServerId,
    string ServerName,
    int Stage,
    string Status,
    string? Error,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt);

public sealed record AgentUpdateJobResponse(
    Guid Id,
    Guid ReleaseId,
    string Version,
    string Platform,
    string Arch,
    string ScopeMode,
    string? ScopeValue,
    string Status,
    int Stage,
    string? CreatedByName,
    DateTimeOffset CreatedAt,
    IReadOnlyList<AgentUpdateTargetResponse> Targets);

public sealed record AgentUpdateJobListResponse(
    IReadOnlyList<AgentUpdateJobResponse> Items,
    string? NextCursor);
