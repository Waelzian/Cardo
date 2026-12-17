using System.IO.Pipelines;
using System.Text;
using System.Text.Json;
using Cardo.Data;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using static Cardo.ServerControl.Services.ServerFileSupport;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 在线文本编辑保存：以 expected SHA-256 作为乐观锁，复用覆盖上传通道，
/// 代理在替换前校验磁盘当前哈希，不一致返回 file_conflict。
/// </summary>
public sealed class ServerFileEditService(
    CardoDbContext db,
    ServerFileUploadService uploads,
    AuditEventWriter audit)
{
    public const int MaxContentBytes = 2 * 1024 * 1024;

    public async Task<SaveServerFileResponse> SaveAsync(
        Guid serverId,
        SaveServerFileRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await RequireServerAsync(db, serverId, cancellationToken);
        EnsureFilesEnabled(server);
        EnsureNotReadOnly(server);

        var path = ServerPathPolicy.RequireWritablePath(request.Path);
        if (request.Content is null)
        {
            throw BusinessErrorException.Invalid("invalid_content", "文件内容不能为空。");
        }

        var expected = string.IsNullOrWhiteSpace(request.ExpectedSha256)
            ? null
            : request.ExpectedSha256.Trim().ToLowerInvariant();

        if (expected is not null && (expected.Length != 64 || !expected.All(Uri.IsHexDigit)))
        {
            throw BusinessErrorException.InvalidField("invalid_expected_sha256", "expectedSha256", "expectedSha256 必须是 SHA-256 十六进制串。");
        }

        var bytes = Encoding.UTF8.GetBytes(request.Content);
        if (bytes.Length > MaxContentBytes)
        {
            throw new BusinessErrorException(413, "file_too_large", "在线编辑仅支持不超过 2MB 的文本。");
        }

        await using var memory = new MemoryStream(bytes, writable: false);
        var reader = PipeReader.Create(memory);

        var transfer = await uploads.UploadAsync(
            serverId,
            path,
            reader,
            // 无基线（另存副本）时不覆盖同名文件，避免静默冲掉已有副本。
            overwrite: expected is not null,
            requestedTransferId: null,
            baseSha256: expected,
            actor,
            cancellationToken,
            onCompleted: completed => audit.WriteAsync(
                "server.file.edit",
                actor.Id,
                actor.Name,
                "server",
                serverId.ToString(),
                JsonSerializer.Serialize(new
                {
                    path,
                    beforeSha256 = expected,
                    afterSha256 = completed.Sha256,
                    bytes = bytes.Length,
                    success = completed.Status == "succeeded",
                    error = completed.Error,
                }),
                actor.IpAddress,
                cancellationToken,
                result: completed.Status == "succeeded" ? "success" : "failure"));

        if (!string.Equals(transfer.Status, "succeeded", StringComparison.Ordinal))
        {
            throw new BusinessErrorException(502, "agent_file_error", transfer.Error ?? "文件保存失败。");
        }

        return new SaveServerFileResponse(transfer.Sha256 ?? string.Empty, bytes.Length);
    }
}
