using Microsoft.AspNetCore.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>Agent 发行包上传、签名、列表与删除。文件本体落在 Server:Agents:AgentReleasesPath。</summary>
public sealed partial class AgentReleaseService(
    CardoDbContext db,
    AgentUpdateKeyService keys,
    AuditEventWriter audit,
    IOptions<ServerOptions> options,
    IClock clock)
{
    private const long MaxReleaseBytes = 200L * 1024 * 1024;

    public async Task<IReadOnlyList<AgentReleaseResponse>> ListAsync(CancellationToken cancellationToken)
    {
        var rows = await db.AgentReleases
            .AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        return rows.Select(ToResponse).ToList();
    }

    public async Task<AgentReleaseResponse> UploadAsync(
        string version,
        string platform,
        string arch,
        IFormFile file,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var normalizedVersion = (version ?? string.Empty).Trim();
        if (!VersionPattern().IsMatch(normalizedVersion))
        {
            throw BusinessErrorException.InvalidField("invalid_version", "version", "版本号格式不合法。");
        }

        var normalizedPlatform = (platform ?? string.Empty).Trim().ToLowerInvariant();
        if (normalizedPlatform is not ("linux" or "windows"))
        {
            throw BusinessErrorException.InvalidField("invalid_platform", "platform", "平台只能是 linux 或 windows。");
        }

        var normalizedArch = (arch ?? string.Empty).Trim().ToLowerInvariant();
        if (normalizedArch is not ("amd64" or "arm64"))
        {
            throw BusinessErrorException.InvalidField("invalid_arch", "arch", "架构只能是 amd64 或 arm64。");
        }

        if (file is null || file.Length is <= 0 or > MaxReleaseBytes)
        {
            throw BusinessErrorException.InvalidField("invalid_file", "file", "发行包需为 1 字节到 200MB 的文件。");
        }

        var extension = Path.GetExtension(file.FileName);
        if (extension.Length is 0 or > 8 || extension.Any(ch => !char.IsLetterOrDigit(ch) && ch != '.'))
        {
            // 无扩展名（Linux 二进制常见）统一落为 .bin，保证下载端点能枚举到文件。
            extension = ".bin";
        }

        var id = Guid.CreateVersion7();
        var directory = ResolveDirectory();
        Directory.CreateDirectory(directory);
        var finalPath = Path.Combine(directory, id.ToString("N") + extension.ToLowerInvariant());
        var tempPath = finalPath + ".tmp";

        string sha256;
        long size;

        await using (var source = file.OpenReadStream())
        await using (var target = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[128 * 1024];
            size = 0;

            while (true)
            {
                var read = await source.ReadAsync(buffer, cancellationToken);
                if (read == 0)
                {
                    break;
                }

                size += read;
                if (size > MaxReleaseBytes)
                {
                    await target.DisposeAsync();
                    File.Delete(tempPath);
                    throw new BusinessErrorException(413, "file_too_large", "发行包超过 200MB。");
                }

                hash.AppendData(buffer, 0, read);
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }

            sha256 = Convert.ToHexStringLower(hash.GetHashAndReset());
        }

        File.Move(tempPath, finalPath);

        var manifest = AgentReleaseManifest.Build(normalizedVersion, normalizedPlatform, normalizedArch, sha256, size);
        var signer = await keys.GetAsync(cancellationToken);
        var signature = signer.Sign(System.Text.Encoding.UTF8.GetBytes(manifest));

        var release = new AgentRelease
        {
            Id = id,
            Version = normalizedVersion,
            Platform = normalizedPlatform,
            Arch = normalizedArch,
            Sha256 = sha256,
            SizeBytes = size,
            Signature = Convert.ToBase64String(signature),
            FileName = $"{normalizedVersion}-{normalizedPlatform}-{normalizedArch}{extension}",
            CreatedByUserId = actor.Id,
            CreatedByName = ServerCommandSupport.Trim(actor.Name, 128),
            CreatedAt = clock.UtcNow,
        };

        db.AgentReleases.Add(release);

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "server.agent_release.created",
                actor.Id,
                actor.Name,
                "agent_release",
                release.Id.ToString(),
                JsonSerializer.Serialize(new
                {
                    release.Version,
                    release.Platform,
                    release.Arch,
                    release.Sha256,
                    release.SizeBytes,
                }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            File.Delete(finalPath);
            throw BusinessErrorException.Conflict("release_exists", "同一版本、平台与架构的发行包已存在。");
        }
        catch
        {
            File.Delete(finalPath);
            throw;
        }

        return ToResponse(release);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var release = await db.AgentReleases.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("Agent 发行包");

        if (await db.AgentUpdateJobs.AnyAsync(x => x.ReleaseId == id, cancellationToken))
        {
            throw BusinessErrorException.Conflict("release_in_use", "已有更新任务引用该发行包，不能删除。");
        }

        db.AgentReleases.Remove(release);

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "server.agent_release.deleted",
                actor.Id,
                actor.Name,
                "agent_release",
                release.Id.ToString(),
                JsonSerializer.Serialize(new { release.Version, release.Platform, release.Arch }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        TryDeleteFile(release);
    }

    public async Task<AgentRelease> GetAsync(Guid id, CancellationToken cancellationToken)
        => await db.AgentReleases
               .AsNoTracking()
               .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
           ?? throw BusinessErrorException.NotFound("Agent 发行包");

    public (string Path, string FileName)? ResolveFile(AgentRelease release)
    {
        var directory = ResolveDirectory();
        if (!Directory.Exists(directory))
        {
            return null;
        }

        var candidate = Directory.EnumerateFiles(directory, release.Id.ToString("N") + "*")
            .FirstOrDefault(path =>
                !path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                && !path.EndsWith(".old", StringComparison.OrdinalIgnoreCase)
                && !path.EndsWith(".bak", StringComparison.OrdinalIgnoreCase));

        return candidate is null ? null : (candidate, release.FileName);
    }

    public string ResolveDirectory()
    {
        var configured = options.Value.AgentReleasesPath;
        return Path.GetFullPath(string.IsNullOrWhiteSpace(configured) ? "agent-releases" : configured);
    }

    private void TryDeleteFile(AgentRelease release)
    {
        var file = ResolveFile(release);
        if (file is not null)
        {
            try
            {
                File.Delete(file.Value.Path);
            }
            catch (IOException)
            {
            }
        }
    }

    public static AgentReleaseResponse ToResponse(AgentRelease release)
        => new(
            release.Id,
            release.Version,
            release.Platform,
            release.Arch,
            release.Sha256,
            release.SizeBytes,
            release.FileName,
            release.CreatedByName,
            release.CreatedAt);

    [GeneratedRegex("^[0-9A-Za-z][0-9A-Za-z.+-]{0,63}$")]
    private static partial Regex VersionPattern();
}
