namespace Cardo.ServerControl.Contracts;

public sealed record ServerFileEntryResponse(
    string Name,
    string Path,
    bool IsDirectory,
    long Size,
    DateTimeOffset? ModifiedAt,
    string Mode);

public sealed record ServerFileListResponse(
    Guid ServerId,
    string Path,
    IReadOnlyList<ServerFileEntryResponse> Entries,
    bool Truncated);

public sealed record ServerFileOpRequest(
    string Path,
    string? Destination,
    bool Recursive);

public sealed record ServerFileOpResponse(bool Success, string Path, string? Error);

public sealed record ServerFileTransferResponse(
    Guid Id,
    Guid ServerId,
    string Direction,
    string Path,
    long SizeBytes,
    string? Sha256,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    string? Error);

public sealed record ServerFileTransferListResponse(
    IReadOnlyList<ServerFileTransferResponse> Items,
    string? NextCursor);

/// <summary>在线编辑读取；二进制、非 UTF-8 或超限时 content 为空且 readOnly=true。</summary>
public sealed record ServerFileContentResponse(
    string Path,
    string? Content,
    string? Sha256,
    long Size,
    bool Truncated,
    bool ReadOnly,
    string Encoding,
    bool HasBom,
    bool Crlf);

public sealed record SaveServerFileRequest(
    string Path,
    string Content,
    string? ExpectedSha256);

public sealed record SaveServerFileResponse(string Sha256, long Size);
