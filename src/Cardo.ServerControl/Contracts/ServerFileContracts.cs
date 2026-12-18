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

/// <summary>批量删除；递归由调用方对目录显式声明。</summary>
public sealed record ServerFileBatchRequest(IReadOnlyList<string> Paths, bool Recursive);

/// <summary>批量移动到目标目录，目标必须已存在且在同一文件根目录内。</summary>
public sealed record ServerFileMoveRequest(IReadOnlyList<string> Paths, string Destination);

/// <summary>权限位按十进制传输（0644 → 420）；缺失为非法请求，递归只作用于目录。</summary>
public sealed record ServerFileChmodRequest(
    IReadOnlyList<string> Paths,
    int? Mode,
    bool Recursive);

/// <summary>压缩目标为压缩包文件路径；格式为空时按扩展名推断。</summary>
public sealed record ServerFileCompressRequest(
    IReadOnlyList<string> Paths,
    string Destination,
    string? Format);

public sealed record ServerFileExtractRequest(
    string Path,
    string? Destination,
    string? Format);
