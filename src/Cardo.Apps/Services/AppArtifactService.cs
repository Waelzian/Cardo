using System.Security.Cryptography;
using System.Text.Json;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Cardo.Apps.Services;

/// <summary>
/// 原生程序制品存储：上传落盘并计算 SHA-256，下载使用短期令牌控制访问。
/// 只接受控制面生成的随机文件名，避免路径穿越。
/// </summary>
public sealed class AppArtifactService(
    IOptions<AppStoreOptions> options,
    AppArtifactTokenService tokens)
{
    private const string DownloadPrefix = "/api/apps/artifacts/";
    private static readonly JsonSerializerOptions MetadataJson = new(JsonSerializerDefaults.Web);

    public async Task<AppArtifactResponse> UploadAsync(
        IFormFile file,
        CancellationToken cancellationToken)
    {
        var limits = options.Value;
        if (file is null || file.Length is <= 0 || file.Length > limits.MaxArtifactBytes)
        {
            throw BusinessErrorException.InvalidField(
                "invalid_file",
                "file",
                $"制品需为 1 字节到 {limits.MaxArtifactBytes / (1024 * 1024)}MB 的文件。");
        }

        var directory = ResolveDirectory();
        Directory.CreateDirectory(directory);

        var id = Guid.CreateVersion7();
        var extension = NormalizeExtension(file.FileName);
        var finalPath = Path.Combine(directory, id.ToString("N") + extension);
        var tempPath = finalPath + ".tmp";

        string hash;
        long size;
        try
        {
            (hash, size) = await CopyWithHashAsync(file, tempPath, limits.MaxArtifactBytes, cancellationToken);
            File.Move(tempPath, finalPath, overwrite: false);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }

        var fileName = string.IsNullOrWhiteSpace(file.FileName)
            ? "artifact" + extension
            : Path.GetFileName(file.FileName);

        var record = new AppArtifactRecord(fileName, hash, size, DateTimeOffset.UtcNow);
        await File.WriteAllTextAsync(
            MetadataPath(directory, id),
            JsonSerializer.Serialize(record, MetadataJson),
            cancellationToken);

        return new AppArtifactResponse(
            id,
            $"{DownloadPrefix}{id:N}",
            hash,
            size,
            fileName);
    }

    /// <summary>解析下载文件；令牌无效或记录缺失时返回 null。</summary>
    public (string Path, string FileName)? Resolve(Guid id, string? token)
    {
        if (!tokens.Validate(token, id))
        {
            return null;
        }

        var directory = ResolveDirectory();
        var metadataPath = MetadataPath(directory, id);
        if (!File.Exists(metadataPath))
        {
            return null;
        }

        AppArtifactRecord? record;
        try
        {
            record = JsonSerializer.Deserialize<AppArtifactRecord>(
                File.ReadAllText(metadataPath),
                MetadataJson);
        }
        catch (JsonException)
        {
            return null;
        }

        if (record is null)
        {
            return null;
        }

        var candidate = Directory
            .EnumerateFiles(directory, id.ToString("N") + ".*")
            .FirstOrDefault(path => !path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                                    && !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                                    && !path.EndsWith(".meta", StringComparison.OrdinalIgnoreCase));

        return candidate is null ? null : (candidate, record.FileName);
    }

    /// <summary>为计划中的控制面相对制品地址追加短期下载令牌；外部 URL 原样返回。</summary>
    public string SignUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith(DownloadPrefix, StringComparison.Ordinal))
        {
            return url;
        }

        var rest = url[DownloadPrefix.Length..];
        var idPart = rest.Split('?', '/')[0];
        if (!Guid.TryParse(idPart, out var id))
        {
            return url;
        }

        return $"{DownloadPrefix}{id:N}?token={Uri.EscapeDataString(tokens.Create(id))}";
    }

    private string ResolveDirectory()
    {
        var configured = options.Value.ArtifactsPath;
        return Path.GetFullPath(string.IsNullOrWhiteSpace(configured) ? "app-artifacts" : configured);
    }

    private static string MetadataPath(string directory, Guid id)
        => Path.Combine(directory, id.ToString("N") + ".json");

    private static string NormalizeExtension(string? fileName)
    {
        var extension = Path.GetExtension(fileName ?? string.Empty);
        if (extension.Length is 0 or > 16)
        {
            return ".bin";
        }

        var normalized = extension.ToLowerInvariant();
        if (normalized is ".json" or ".tmp" or ".meta")
        {
            return ".bin";
        }

        return extension.All(ch => char.IsLetterOrDigit(ch) || ch is '.' or '-' or '_')
            ? normalized
            : ".bin";
    }

    private static async Task<(string Hash, long Size)> CopyWithHashAsync(
        IFormFile file,
        string destination,
        long maxBytes,
        CancellationToken cancellationToken)
    {
        await using var source = file.OpenReadStream();
        await using var target = new FileStream(
            destination,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            128 * 1024,
            FileOptions.Asynchronous);

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[128 * 1024];
        var size = 0L;

        while (true)
        {
            var read = await source.ReadAsync(buffer, cancellationToken);
            if (read == 0)
            {
                break;
            }

            size += read;
            if (size > maxBytes)
            {
                throw BusinessErrorException.InvalidField(
                    "invalid_file",
                    "file",
                    "制品超过大小上限。");
            }

            hash.AppendData(buffer, 0, read);
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }

        await target.FlushAsync(cancellationToken);
        return (Convert.ToHexStringLower(hash.GetHashAndReset()), size);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // 临时文件清理失败不影响主流程。
        }
    }

    private sealed record AppArtifactRecord(
        string FileName,
        string Sha256,
        long Size,
        DateTimeOffset CreatedAt);
}
