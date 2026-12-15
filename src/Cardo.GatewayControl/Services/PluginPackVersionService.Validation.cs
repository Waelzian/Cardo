using System.Security.Cryptography;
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

public sealed partial class PluginPackVersionService
{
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
