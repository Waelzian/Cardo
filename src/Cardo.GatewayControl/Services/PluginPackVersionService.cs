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
public sealed partial class PluginPackVersionService(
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
}
