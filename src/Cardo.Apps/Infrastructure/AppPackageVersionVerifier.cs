using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using YamlDotNet.Core;

namespace Cardo.Apps.Infrastructure;

/// <summary>加载并验证应用包版本：规范化 manifest、SHA-256、签名和字段规则必须全部通过。</summary>
public sealed class AppPackageVersionVerifier(
    CardoDbContext db,
    AppPackageValidator validator,
    AppPackageSigningKeyService signingKeys,
    ILogger<AppPackageVersionVerifier> logger)
{
    public async Task<VerifiedPackageVersion> LoadAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var version = await db.AppPackageVersions
                          .AsNoTracking()
                          .FirstOrDefaultAsync(x => x.Id == versionId, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("应用包版本");
        var package = await db.AppPackages
                          .AsNoTracking()
                          .FirstOrDefaultAsync(x => x.Id == version.PackageId, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("应用包");

        var manifest = await VerifyAsync(version, cancellationToken);
        return new VerifiedPackageVersion(version, package, manifest);
    }

    public async Task<AppPackageManifest> VerifyAsync(
        AppPackageVersion version,
        CancellationToken cancellationToken)
    {
        AppPackageManifest parsed;
        try
        {
            parsed = AppPackageManifestParser.Parse(version.ManifestJson);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or YamlException)
        {
            logger.LogError(ex, "应用包 {PackageId} 版本 {Version} 的 manifest 无法解析。",
                version.PackageId, version.Version);
            throw BusinessErrorException.Conflict(
                "app_package_manifest_corrupted",
                "应用包 manifest 已损坏，无法校验；请发布新版本修复。");
        }

        var canonical = AppPackageManifestParser.Canonicalize(parsed);
        if (!string.Equals(canonical, version.ManifestJson, StringComparison.Ordinal))
        {
            logger.LogError("应用包 {PackageId} 版本 {Version} 的 manifest 不是规范化形式。",
                version.PackageId, version.Version);
            throw BusinessErrorException.Conflict(
                "app_package_manifest_corrupted",
                "应用包 manifest 已损坏，无法校验；请发布新版本修复。");
        }

        var sha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
        if (!string.Equals(sha, version.ManifestSha256, StringComparison.OrdinalIgnoreCase))
        {
            logger.LogError("应用包 {PackageId} 版本 {Version} 的 SHA-256 不一致。",
                version.PackageId, version.Version);
            throw BusinessErrorException.Conflict(
                "app_package_manifest_corrupted",
                "应用包 manifest 摘要不一致；请发布新版本修复。");
        }

        var signer = await signingKeys.GetAsync(cancellationToken);
        using (signer)
        {
            if (!signer.Verify(canonical, version.Signature))
            {
                logger.LogError("应用包 {PackageId} 版本 {Version} 签名校验失败。",
                    version.PackageId, version.Version);
                throw BusinessErrorException.Conflict(
                    "app_package_signature_invalid",
                    "应用包签名校验失败；请确认签名密钥未被更换，并发布新版本。");
            }
        }

        try
        {
            return validator.Validate(parsed);
        }
        catch (BusinessErrorException ex)
        {
            logger.LogError(ex, "应用包 {PackageId} 版本 {Version} 重新校验失败。",
                version.PackageId, version.Version);
            throw BusinessErrorException.Conflict(
                "app_package_manifest_corrupted",
                $"应用包 manifest 不再通过校验：{ex.Message}");
        }
    }
}

public sealed record VerifiedPackageVersion(
    AppPackageVersion Version,
    AppPackage Package,
    AppPackageManifest Manifest);
