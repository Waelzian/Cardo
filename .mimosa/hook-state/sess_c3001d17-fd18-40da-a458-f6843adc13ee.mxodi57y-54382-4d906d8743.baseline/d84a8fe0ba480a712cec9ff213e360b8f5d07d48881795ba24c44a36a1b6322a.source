using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Security;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NuGet.Versioning;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 插件包二进制版本：上传、解包校验、签名、审批、撤销、归档读取。
/// manifest 是版本元数据唯一来源；归档加密存储，接口不返回密文。
/// </summary>
public sealed class PluginPackVersionService(
    CardoDbContext db,
    GatewaySecretProtector protector,
    IOptions<PluginPackageOptions> options,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PluginPackVersionListResponse> ListAsync(
        Guid packId,
        CancellationToken cancellationToken)
    {
        var pack = await db.GatewayPluginPacks
                       .AsNoTracking()
                       .FirstOrDefaultAsync(x => x.Id == packId && x.DeletedAt == null, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("插件包");

        var versions = await db.GatewayPluginPackVersions
            .AsNoTracking()
            .Where(x => x.PackId == packId)
            .OrderByDescending(x => x.UploadedAt)
            .ToListAsync(cancellationToken);

        return new PluginPackVersionListResponse(
            pack.Id,
            pack.Name,
            versions.Select(x => ToResponse(pack, x)).ToList());
    }

    public async Task<PluginPackVersionResponse> GetAsync(
        Guid packId,
        Guid versionId,
        CancellationToken cancellationToken)
    {
        var (pack, version) = await LoadAsync(packId, versionId, cancellationToken);
        return ToResponse(pack, version);
    }

    public async Task<PluginPackVersionResponse> UploadAsync(
        Guid? packId,
        string fileName,
        byte[] archive,
        Actor actor,
        CancellationToken cancellationToken)
    {
        _ = fileName;
        var parsed = PluginPackageArchive.Read(archive, options.Value);
        var values = PluginPackManifest.ReadValues(parsed.Manifest);
        PluginPackService.EnsureNotBuiltin(values.Name);

        ValidateFiles(parsed, values);
        var signature = ValidateSignature(parsed.Manifest);

        var pack = packId is { } id
            ? await db.GatewayPluginPacks
                  .AsNoTracking()
                  .Include(x => x.Versions)
                  .FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, cancellationToken)
              ?? throw BusinessErrorException.NotFound("插件包")
            : await db.GatewayPluginPacks
                .AsNoTracking()
                .Include(x => x.Versions)
                .FirstOrDefaultAsync(x => x.Name == values.Name && x.DeletedAt == null, cancellationToken);

        if (pack is not null && !string.Equals(pack.Name, values.Name, StringComparison.Ordinal))
        {
            throw BusinessErrorException.Invalid(
                "plugin_pack_manifest_invalid",
                "manifest.name 与目标插件包不一致。");
        }

        var now = clock.UtcNow;
        var isNewPack = pack is null;

        if (isNewPack)
        {
            pack = new GatewayPluginPack
            {
                Id = Guid.CreateVersion7(),
                Name = values.Name,
                DisplayName = values.DisplayName,
                Category = values.Category,
                Description = values.Description,
                DocsUrl = values.DocsUrl,
                Source = PluginPackSources.Manual,
                Status = values.Status,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actor.Id,
            };
        }

        if (!isNewPack && pack!.Versions.Any(x => x.Version == values.Version))
        {
            throw BusinessErrorException.Conflict(
                "plugin_pack_version_exists",
                $"插件包 {values.Name} 的版本 {values.Version} 已存在。");
        }

        var version = new GatewayPluginPackVersion
        {
            Id = Guid.CreateVersion7(),
            PackId = pack!.Id,
            Version = values.Version,
            Manifest = parsed.Manifest.ToJsonString(),
            ArchiveCiphertext = protector.ProtectPluginArchive(archive),
            ArchiveSha256 = parsed.Sha256,
            ArchiveSize = archive.Length,
            Signature = signature.Value,
            SigningKeyId = signature.KeyId,
            SignatureStatus = signature.KeyId is null
                ? PluginPackSignatureStatuses.Unsigned
                : PluginPackSignatureStatuses.Valid,
            Status = PluginPackVersionStatuses.Uploaded,
            UploadedBy = actor.Id,
            UploadedAt = now,
            CreatedAt = now,
            UpdatedAt = now,
        };

        if (isNewPack)
        {
            db.GatewayPluginPacks.Add(pack!);
            pack!.Versions.Add(version);
        }
        else
        {
            db.GatewayPluginPackVersions.Add(version);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("plugin_pack_version_exists", "该插件版本已存在。");
        }

        await audit.WriteAsync(
            "gateway.plugin_pack.version_uploaded",
            actor.Id,
            actor.Name,
            "gateway_plugin_pack",
            pack.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                name = pack.Name,
                version = version.Version,
                signature = version.SignatureStatus,
                sha256 = version.ArchiveSha256,
            }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(pack, version);
    }

    public async Task<PluginPackVersionResponse> ApproveAsync(
        Guid packId,
        Guid versionId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var (pack, version) = await LoadAsync(packId, versionId, cancellationToken);

        if (version.Status != PluginPackVersionStatuses.Uploaded)
        {
            throw BusinessErrorException.Conflict("plugin_pack_version_status", "只有待审批版本可以批准。");
        }

        if (options.Value.RequireDualApproval && version.UploadedBy == actor.Id)
        {
            throw BusinessErrorException.Conflict(
                "plugin_pack_self_approval",
                "上传人不能批准自己的插件包，需要另一位网关写入用户审批。");
        }

        if (options.Value.RequireSignature
            && version.SignatureStatus != PluginPackSignatureStatuses.Valid)
        {
            throw BusinessErrorException.Invalid(
                "plugin_pack_signature_required",
                "当前环境要求签名插件包。");
        }

        var now = clock.UtcNow;
        version.Status = PluginPackVersionStatuses.Approved;
        version.ApprovedBy = actor.Id;
        version.ApprovedAt = now;
        version.UpdatedAt = now;
        await RecomputeCurrentAsync(pack, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.plugin_pack.version_approved",
            actor.Id,
            actor.Name,
            "gateway_plugin_pack",
            pack.Id.ToString(),
            JsonSerializer.Serialize(new { name = pack.Name, version = version.Version }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(pack, version);
    }

    public async Task<PluginPackVersionResponse> RevokeAsync(
        Guid packId,
        Guid versionId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var (pack, version) = await LoadAsync(packId, versionId, cancellationToken);

        if (version.Status != PluginPackVersionStatuses.Approved)
        {
            throw BusinessErrorException.Conflict("plugin_pack_version_status", "只有已批准版本可以撤销。");
        }

        var now = clock.UtcNow;
        version.Status = PluginPackVersionStatuses.Revoked;
        version.UpdatedAt = now;
        await RecomputeCurrentAsync(pack, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.plugin_pack.version_revoked",
            actor.Id,
            actor.Name,
            "gateway_plugin_pack",
            pack.Id.ToString(),
            JsonSerializer.Serialize(new { name = pack.Name, version = version.Version }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(pack, version);
    }

    public async Task DeleteAsync(
        Guid packId,
        Guid versionId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var (pack, version) = await LoadAsync(packId, versionId, cancellationToken);

        if (version.Status != PluginPackVersionStatuses.Uploaded)
        {
            throw BusinessErrorException.Conflict("plugin_pack_version_status", "只有待审批版本可以删除。");
        }

        var installed = await db.GatewayPluginInstallations.AnyAsync(
            x => x.VersionId == versionId && x.Status != PluginInstallationStatuses.Removed,
            cancellationToken);

        if (installed)
        {
            throw BusinessErrorException.Conflict("plugin_in_use", "该版本已有安装记录。");
        }

        db.GatewayPluginPackVersions.Remove(version);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.plugin_pack.version_deleted",
            actor.Id,
            actor.Name,
            "gateway_plugin_pack",
            pack.Id.ToString(),
            JsonSerializer.Serialize(new { name = pack.Name, version = version.Version }),
            actor.IpAddress,
            cancellationToken);
    }

    public async Task<(byte[] Archive, string FileName)> ReadArchiveAsync(
        Guid packId,
        Guid versionId,
        CancellationToken cancellationToken)
    {
        var (pack, version) = await LoadAsync(packId, versionId, cancellationToken);

        if (version.ArchiveCiphertext is not { Length: > 0 })
        {
            throw BusinessErrorException.Conflict("plugin_pack_archive_missing", "该版本没有二进制归档。");
        }

        var archive = protector.UnprotectPluginArchive(version.ArchiveCiphertext);

        if (!string.Equals(
                Convert.ToHexString(SHA256.HashData(archive)).ToLowerInvariant(),
                version.ArchiveSha256,
                StringComparison.Ordinal))
        {
            throw BusinessErrorException.Conflict("plugin_pack_archive_corrupt", "插件归档校验失败。");
        }

        return (archive, $"{pack.Name}-{version.Version}.tar.gz");
    }

    private async Task<(GatewayPluginPack Pack, GatewayPluginPackVersion Version)> LoadAsync(
        Guid packId,
        Guid versionId,
        CancellationToken cancellationToken)
    {
        var pack = await db.GatewayPluginPacks
                       .Include(x => x.Versions)
                       .FirstOrDefaultAsync(x => x.Id == packId && x.DeletedAt == null, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("插件包");

        var version = pack.Versions.FirstOrDefault(x => x.Id == versionId)
                      ?? throw BusinessErrorException.NotFound("插件版本");

        return (pack, version);
    }

    private async Task RecomputeCurrentAsync(
        GatewayPluginPack pack,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var approved = pack.Versions
            .Where(x => x.Status == PluginPackVersionStatuses.Approved)
            .ToList();

        var current = approved
            .Select(x => new
            {
                Version = x,
                Parsed = NuGetVersion.TryParse(x.Version, out var parsed) ? parsed : null,
            })
            .Where(x => x.Parsed is not null)
            .OrderByDescending(x => x.Parsed)
            .Select(x => x.Version)
            .FirstOrDefault();

        pack.CurrentVersionId = current?.Id;
        pack.CurrentVersion = current;
        pack.UpdatedAt = now;
    }

    private void ValidateFiles(PluginArchiveFiles parsed, PluginPackValues values)
    {
        var allowedRoot = values.Name + ".lua";

        foreach (var path in parsed.Files.Keys)
        {
            var allowed = string.Equals(path, allowedRoot, StringComparison.Ordinal)
                          || (path.StartsWith("lib/", StringComparison.Ordinal)
                              && path.EndsWith(".lua", StringComparison.Ordinal));

            if (!allowed)
            {
                throw BusinessErrorException.Invalid(
                    "plugin_pack_path_invalid",
                    $"插件包包含不允许的文件：{path}。");
            }
        }

        if (!parsed.Files.ContainsKey(allowedRoot))
        {
            throw BusinessErrorException.Invalid(
                "plugin_pack_path_invalid",
                $"插件包缺少入口文件 {allowedRoot}。");
        }

        var declared = (parsed.Manifest["files"] as JsonArray ?? [])
            .Select(x => x as JsonObject)
            .Where(x => x is not null)
            .ToDictionary(
                x => PluginPackManifest.ReadString(x!, "path"),
                x => PluginPackManifest.ReadString(x!, "sha256"),
                StringComparer.Ordinal);

        if (declared.Count != parsed.Files.Count)
        {
            throw BusinessErrorException.Invalid(
                "plugin_pack_file_hash_mismatch",
                "manifest.files 与实际文件数量不一致。");
        }

        foreach (var (path, content) in parsed.Files)
        {
            if (!declared.TryGetValue(path, out var expected))
            {
                throw BusinessErrorException.Invalid(
                    "plugin_pack_file_hash_mismatch",
                    $"manifest.files 缺少 {path}。");
            }

            var actual = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                throw BusinessErrorException.Invalid(
                    "plugin_pack_file_hash_mismatch",
                    $"文件 {path} 的 sha256 不匹配。");
            }
        }
    }

    private (string? KeyId, string? Value) ValidateSignature(JsonObject manifest)
    {
        if (!PluginPackSigning.TryReadSignature(manifest, out var keyId, out var value))
        {
            if (options.Value.RequireSignature)
            {
                throw BusinessErrorException.Invalid(
                    "plugin_pack_signature_required",
                    "当前环境要求签名插件包。");
            }

            return (null, null);
        }

        var key = db.GatewayPluginSigningKeys
            .FirstOrDefault(x => x.KeyId == keyId && x.Enabled);

        if (key is null || !PluginPackSigning.Verify(manifest, key.PublicKey))
        {
            throw BusinessErrorException.Invalid(
                "plugin_pack_signature_invalid",
                $"插件包签名无效或公钥 {keyId} 未注册/已禁用。");
        }

        return (keyId, value);
    }

    private static PluginPackVersionResponse ToResponse(
        GatewayPluginPack pack,
        GatewayPluginPackVersion version)
    {
        var values = PluginPackManifest.ToDefinition(pack, version);
        var warnings = new List<string>();

        if (version.SignatureStatus == PluginPackSignatureStatuses.Unsigned)
        {
            warnings.Add("未签名；生产环境应要求签名包。");
        }

        if (version.ArchiveCiphertext is not { Length: > 0 })
        {
            warnings.Add("manifest-only 版本，没有可安装的二进制归档。");
        }

        if (values.VersionRange is null)
        {
            warnings.Add("未声明 APISIX 版本范围。");
        }

        return new PluginPackVersionResponse(
            version.Id,
            pack.Id,
            pack.Name,
            values.DisplayName,
            version.Version,
            version.Status,
            version.SignatureStatus,
            version.SigningKeyId,
            version.ArchiveSha256,
            version.ArchiveSize,
            version.ArchiveCiphertext is { Length: > 0 },
            version.Manifest,
            version.UploadedAt,
            version.ApprovedAt,
            warnings);
    }
}
