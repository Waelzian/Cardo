using System.Security.Cryptography;
using System.Text;
using Cardo.Apps.Infrastructure;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.Apps.Services;

/// <summary>内置包种子的处理结果，用于区分“首次发布”“自愈重签”“无需变更”。</summary>
public enum BuiltinSeedOutcome
{
    Created,
    Healed,
    Unchanged,
}

public sealed record BuiltinSeedResult(BuiltinSeedOutcome Outcome, string Slug, string Version);

public sealed partial class AppPackageService
{
    /// <summary>
    /// 内置包种子：不存在则发布；已存在则校验规范化 manifest 与当前签名，
    /// 任一不通过即用嵌入定义重新规范化并重签，保证数据库在迁移或密钥轮换后自愈。
    /// </summary>
    public async Task<BuiltinSeedResult> SeedBuiltinAsync(
        string manifestText,
        string? releaseNotes,
        CancellationToken cancellationToken)
    {
        var prepared = await PrepareAsync(manifestText, cancellationToken);
        var metadata = prepared.Manifest.Metadata;

        var package = await db.AppPackages.FirstOrDefaultAsync(
            x => x.Slug == metadata.Slug && x.DeletedAt == null,
            cancellationToken);

        if (package is null || package.Source != AppPackageSources.Builtin)
        {
            await InsertVersionAsync(
                prepared,
                releaseNotes,
                AppPackageSources.Builtin,
                "系统",
                null,
                "系统",
                cancellationToken);
            return new BuiltinSeedResult(BuiltinSeedOutcome.Created, metadata.Slug, metadata.Version);
        }

        var version = await db.AppPackageVersions.FirstOrDefaultAsync(
            x => x.PackageId == package.Id && x.Version == metadata.Version,
            cancellationToken);

        if (version is null)
        {
            await InsertVersionAsync(
                prepared,
                releaseNotes,
                AppPackageSources.Builtin,
                "系统",
                null,
                "系统",
                cancellationToken);
            return new BuiltinSeedResult(BuiltinSeedOutcome.Created, metadata.Slug, metadata.Version);
        }

        var storedCanonical = TryCanonicalize(version);
        var manifestIntact = string.Equals(version.ManifestJson, prepared.Canonical, StringComparison.Ordinal);
        var signatureIntact = storedCanonical is not null
                              && await VerifyWithCurrentKeyAsync(storedCanonical, version.Signature, cancellationToken);

        if (manifestIntact && signatureIntact)
        {
            return new BuiltinSeedResult(BuiltinSeedOutcome.Unchanged, metadata.Slug, metadata.Version);
        }

        version.ManifestJson = prepared.Canonical;
        version.ManifestSha256 = prepared.Sha256;
        version.Signature = prepared.Signature;
        package.Name = metadata.Name;
        package.Description = metadata.Description;
        package.IconUrl = metadata.IconUrl;
        package.System = metadata.System;
        package.UpdatedAt = clock.UtcNow;
        package.CurrentVersionId ??= version.Id;

        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "内置应用包 {Slug} {Version} 存量记录校验失败（manifest 一致={ManifestIntact}，签名有效={SignatureIntact}），已用嵌入定义重新规范化并重签。",
            metadata.Slug,
            metadata.Version,
            manifestIntact,
            signatureIntact);

        return new BuiltinSeedResult(BuiltinSeedOutcome.Healed, metadata.Slug, metadata.Version);
    }

    /// <summary>
    /// 嵌入资源中已不存在的内置包从商店下架；仍有部署引用的保留记录并告警，
    /// 避免自动清理影响正在运行的部署或有待迁移的历史记录。
    /// </summary>
    public async Task RetireMissingBuiltinsAsync(
        IReadOnlySet<string> activeSlugs,
        CancellationToken cancellationToken)
    {
        var builtins = await db.AppPackages
            .Where(x => x.DeletedAt == null && x.Source == AppPackageSources.Builtin)
            .ToListAsync(cancellationToken);
        var stale = builtins.Where(x => !activeSlugs.Contains(x.Slug)).ToList();
        if (stale.Count == 0)
        {
            return;
        }

        var now = clock.UtcNow;
        foreach (var package in stale)
        {
            if (await db.AppDeployments.AnyAsync(x => x.PackageId == package.Id, cancellationToken))
            {
                logger.LogWarning(
                    "内置应用包 {Slug} 已不在内置目录中，但仍被部署引用，保留记录。",
                    package.Slug);
                continue;
            }

            package.DeletedAt = now;
            package.UpdatedAt = now;
            logger.LogInformation(
                "内置应用包 {Slug} 已不在内置目录中，已从应用商店下架。",
                package.Slug);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>解析、校验、规范化并用当前密钥签名；发布与内置包自愈共用同一口径。</summary>
    private async Task<PreparedManifest> PrepareAsync(
        string manifestText,
        CancellationToken cancellationToken)
    {
        if (Encoding.UTF8.GetByteCount(manifestText) > options.Value.MaxManifestBytes)
        {
            throw BusinessErrorException.Invalid("invalid_manifest", "manifest 超过大小上限。");
        }

        AppPackageManifest manifest;
        try
        {
            manifest = AppPackageManifestParser.Parse(manifestText);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Text.Json.JsonException or YamlDotNet.Core.YamlException)
        {
            throw BusinessErrorException.Invalid("invalid_manifest", ex.Message);
        }

        manifest = validator.Validate(manifest);
        var canonical = AppPackageManifestParser.Canonicalize(manifest);
        var sha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)))
            .ToLowerInvariant();

        var signer = await signingKeys.GetAsync(cancellationToken);
        using (signer)
        {
            return new PreparedManifest(manifest, canonical, sha, signer.Sign(canonical));
        }
    }

    private static string? TryCanonicalize(AppPackageVersion version)
    {
        try
        {
            return AppPackageManifestParser.Canonicalize(
                AppPackageManifestParser.Parse(version.ManifestJson));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Text.Json.JsonException or YamlDotNet.Core.YamlException)
        {
            return null;
        }
    }

    private async Task<bool> VerifyWithCurrentKeyAsync(
        string canonical,
        string signature,
        CancellationToken cancellationToken)
    {
        var signer = await signingKeys.GetAsync(cancellationToken);
        using (signer)
        {
            return signer.Verify(canonical, signature);
        }
    }

    private sealed record PreparedManifest(
        AppPackageManifest Manifest,
        string Canonical,
        string Sha256,
        string Signature);
}
