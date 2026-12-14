using System.Text.Json;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NuGet.Versioning;

namespace Cardo.Apps.Services;

/// <summary>应用包目录：发布不可变版本、校验签名、维护当前版本指针。</summary>
public sealed partial class AppPackageService(
    CardoDbContext db,
    AppPackageValidator validator,
    AppPackageSigningKeyService signingKeys,
    AuditEventWriter audit,
    IClock clock,
    IOptions<AppStoreOptions> options,
    ILogger<AppPackageService> logger)
{
    public async Task<AppPackageListResponse> ListAsync(
        string? search,
        bool? system,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        // 自由部署生成的包只在部署详情中出现，不进入商店货架。
        var query = db.AppPackages
            .AsNoTracking()
            .Where(x => x.DeletedAt == null && x.Source != AppPackageSources.Freeform);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x =>
                EF.Functions.ILike(x.Name, $"%{term}%")
                || EF.Functions.ILike(x.Slug, $"%{term}%"));
        }

        if (system is { } flag)
        {
            query = query.Where(x => x.System == flag);
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(x => x.System)
            .ThenBy(x => x.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var ids = rows.Select(x => x.Id).ToList();
        var versionCounts = await db.AppPackageVersions
            .AsNoTracking()
            .Where(x => ids.Contains(x.PackageId))
            .GroupBy(x => x.PackageId)
            .Select(x => new { PackageId = x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.PackageId, x => x.Count, cancellationToken);
        var deploymentCounts = await db.AppDeployments
            .AsNoTracking()
            .Where(x => x.DeletedAt == null && ids.Contains(x.PackageId))
            .GroupBy(x => x.PackageId)
            .Select(x => new { PackageId = x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.PackageId, x => x.Count, cancellationToken);
        var currentVersions = await CurrentVersionsAsync(rows, cancellationToken);

        var items = rows.Select(row => ToSummary(
                row,
                currentVersions.GetValueOrDefault(row.Id),
                versionCounts.GetValueOrDefault(row.Id),
                deploymentCounts.GetValueOrDefault(row.Id)))
            .ToList();

        return new AppPackageListResponse(items, total);
    }

    public async Task<AppStoreSummary> SummaryAsync(CancellationToken cancellationToken)
    {
        var packages = await db.AppPackages
            .AsNoTracking()
            .Where(x => x.DeletedAt == null)
            .GroupBy(x => x.System)
            .Select(x => new { System = x.Key, Count = x.Count() })
            .ToListAsync(cancellationToken);
        var deployments = await db.AppDeployments
            .AsNoTracking()
            .CountAsync(x => x.DeletedAt == null && x.Status != AppDeploymentStatuses.Removed, cancellationToken);

        return new AppStoreSummary(
            packages.Sum(x => x.Count),
            packages.Where(x => x.System).Sum(x => x.Count),
            deployments);
    }

    public async Task<AppPackageDetail> GetAsync(Guid id, CancellationToken cancellationToken)    {
        var package = await db.AppPackages
                          .AsNoTracking()
                          .FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("应用包");

        var versions = await db.AppPackageVersions
            .AsNoTracking()
            .Where(x => x.PackageId == id)
            .OrderByDescending(x => x.PublishedAt)
            .ToListAsync(cancellationToken);

        var current = versions.FirstOrDefault(x => x.Id == package.CurrentVersionId)
                      ?? versions.FirstOrDefault();
        if (current is null)
        {
            throw BusinessErrorException.Conflict(
                "app_package_no_versions",
                "应用包没有任何已发布版本，无法查看详情。");
        }

        await VerifyAsync(current, cancellationToken);

        var deployments = await db.AppDeployments
            .AsNoTracking()
            .CountAsync(x => x.PackageId == id && x.DeletedAt == null, cancellationToken);

        return new AppPackageDetail(
            ToSummary(package, current.Version, versions.Count, deployments),
            current.ManifestJson,
            versions.Select(x => new AppPackageVersionSummary(
                    x.Id,
                    x.Version,
                    x.ManifestSha256,
                    x.Signature,
                    x.ReleaseNotes,
                    x.PublishedByName,
                    x.PublishedAt))
                .ToList());
    }

    public async Task<AppPackageDetail> PublishAsync(
        AppPackagePublishRequest request,
        AppActor actor,
        CancellationToken cancellationToken)
    {
        var id = await PublishCoreAsync(
            request.Manifest,
            request.ReleaseNotes,
            AppPackageSources.Uploaded,
            null,
            actor.Id,
            actor.Name,
            cancellationToken);

        await audit.WriteAsync(
            "app.package.published",
            actor.Id,
            actor.Name,
            "app_package",
            id.ToString(),
            JsonSerializer.Serialize(new { source = AppPackageSources.Uploaded }),
            actor.IpAddress,
            cancellationToken);

        return await GetAsync(id, cancellationToken);
    }

    /// <summary>自由部署：登记一个不进入商店货架的包版本，供部署引用。</summary>
    public async Task<AppPackageDetail> PublishFreeformAsync(
        string manifest,
        string? releaseNotes,
        AppActor actor,
        CancellationToken cancellationToken)
    {
        var id = await PublishCoreAsync(
            manifest,
            releaseNotes,
            AppPackageSources.Freeform,
            null,
            actor.Id,
            actor.Name,
            cancellationToken);

        await audit.WriteAsync(
            "app.package.published",
            actor.Id,
            actor.Name,
            "app_package",
            id.ToString(),
            JsonSerializer.Serialize(new { source = AppPackageSources.Freeform }),
            actor.IpAddress,
            cancellationToken);

        return await GetAsync(id, cancellationToken);
    }

    public async Task<AppPackageDetail> UpdateAsync(
        Guid id,
        AppPackageUpdateRequest request,
        AppActor actor,
        CancellationToken cancellationToken)
    {
        var package = await db.AppPackages.FirstOrDefaultAsync(
                          x => x.Id == id && x.DeletedAt == null,
                          cancellationToken)
                      ?? throw BusinessErrorException.NotFound("应用包");

        if (package.Source == AppPackageSources.Builtin)
        {
            throw BusinessErrorException.Conflict(
                "builtin_package_readonly",
                "内置应用包的名称与描述由 manifest 维护，不能手工修改。");
        }

        var name = (request.Name ?? string.Empty).Trim();
        if (name.Length is 0 or > 200)
        {
            throw BusinessErrorException.Invalid("invalid_name", "名称不能为空且不能超过 200 字符。");
        }

        package.Name = name;
        package.Description = Trim(request.Description, 2000);
        package.IconUrl = Trim(request.IconUrl, 1000);
        package.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "app.package.updated",
            actor.Id,
            actor.Name,
            "app_package",
            id.ToString(),
            JsonSerializer.Serialize(new { package.Slug, package.Name }),
            actor.IpAddress,
            cancellationToken);

        return await GetAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(Guid id, AppActor actor, CancellationToken cancellationToken)
    {
        var package = await db.AppPackages.FirstOrDefaultAsync(
                          x => x.Id == id && x.DeletedAt == null,
                          cancellationToken)
                      ?? throw BusinessErrorException.NotFound("应用包");

        if (package.Source == AppPackageSources.Builtin)
        {
            throw BusinessErrorException.Conflict("builtin_package_readonly", "内置应用包不能删除。");
        }

        var deployed = await db.AppDeployments
            .AsNoTracking()
            .AnyAsync(x => x.PackageId == id, cancellationToken);
        if (deployed)
        {
            throw BusinessErrorException.Conflict(
                "package_in_use",
                "应用包仍被部署引用，删除所有部署后才能删除。");
        }

        package.DeletedAt = clock.UtcNow;
        package.UpdatedAt = package.DeletedAt.Value;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "app.package.deleted",
            actor.Id,
            actor.Name,
            "app_package",
            id.ToString(),
            JsonSerializer.Serialize(new { package.Slug }),
            actor.IpAddress,
            cancellationToken);
    }

    public async Task<AppSigningKeyResponse> GetSigningKeyAsync(CancellationToken cancellationToken)
    {
        var signer = await signingKeys.GetAsync(cancellationToken);
        using (signer)
        {
            return new AppSigningKeyResponse(signer.PublicKeyBase64);
        }
    }

    private async Task<Guid> PublishCoreAsync(
        string manifestText,
        string? releaseNotes,
        string source,
        string? publishedByName,
        Guid? publishedByUserId,
        string? publishedByNameOverride,
        CancellationToken cancellationToken)
    {
        var prepared = await PrepareAsync(manifestText, cancellationToken);
        return await InsertVersionAsync(
            prepared,
            releaseNotes,
            source,
            publishedByName,
            publishedByUserId,
            publishedByNameOverride,
            cancellationToken);
    }

    private async Task<Guid> InsertVersionAsync(
        PreparedManifest prepared,
        string? releaseNotes,
        string source,
        string? publishedByName,
        Guid? publishedByUserId,
        string? publishedByNameOverride,
        CancellationToken cancellationToken)
    {
        var manifest = prepared.Manifest;
        var slug = manifest.Metadata.Slug;
        var package = await db.AppPackages.FirstOrDefaultAsync(
            x => x.Slug == slug && x.DeletedAt == null,
            cancellationToken);

        if (package is not null && package.Source == AppPackageSources.Builtin && source != AppPackageSources.Builtin)
        {
            throw BusinessErrorException.Conflict(
                "builtin_package_readonly",
                "该 slug 属于内置应用包，不能通过上传覆盖。");
        }

        var now = clock.UtcNow;
        if (package is null)
        {
            package = new AppPackage
            {
                Id = Guid.CreateVersion7(),
                Slug = slug,
                Source = source,
                System = manifest.Metadata.System,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.AppPackages.Add(package);
        }

        var exists = await db.AppPackageVersions.AnyAsync(
            x => x.PackageId == package.Id && x.Version == manifest.Metadata.Version,
            cancellationToken);
        if (exists)
        {
            throw BusinessErrorException.Conflict(
                "package_version_exists",
                $"版本 {manifest.Metadata.Version} 已发布；请提升 manifest 版本。");
        }

        package.Name = manifest.Metadata.Name;
        package.Description = manifest.Metadata.Description;
        package.IconUrl = manifest.Metadata.IconUrl;
        package.System = manifest.Metadata.System;
        package.UpdatedAt = now;

        var version = new AppPackageVersion
        {
            Id = Guid.CreateVersion7(),
            PackageId = package.Id,
            Version = manifest.Metadata.Version,
            ManifestJson = prepared.Canonical,
            ManifestSha256 = prepared.Sha256,
            Signature = prepared.Signature,
            ReleaseNotes = Trim(releaseNotes, 4000),
            PublishedByUserId = publishedByUserId,
            PublishedByName = publishedByNameOverride ?? publishedByName,
            PublishedAt = now,
        };
        db.AppPackageVersions.Add(version);

        // Package.CurrentVersionId 与 Version.PackageId 是环；先插入版本，再回写当前版本指针。
        var setCurrent = package.CurrentVersionId is null
                         || await IsNewerAsync(package.CurrentVersionId.Value, version.Version, cancellationToken);
        package.CurrentVersionId = null;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        if (setCurrent)
        {
            package.CurrentVersionId = version.Id;
            package.UpdatedAt = now;
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return package.Id;
    }

    private async Task<bool> IsNewerAsync(
        Guid currentVersionId,
        string candidate,
        CancellationToken cancellationToken)
    {
        var current = await db.AppPackageVersions
            .AsNoTracking()
            .Where(x => x.Id == currentVersionId)
            .Select(x => x.Version)
            .FirstOrDefaultAsync(cancellationToken);

        return current is null
               || (SemanticVersion.TryParse(candidate, out var next)
                   && SemanticVersion.TryParse(current, out var previous)
                   && next > previous);
    }

    private async Task VerifyAsync(AppPackageVersion version, CancellationToken cancellationToken)
    {
        var signer = await signingKeys.GetAsync(cancellationToken);
        using (signer)
        {
            AppPackageManifest manifest;
            try
            {
                manifest = AppPackageManifestParser.Parse(version.ManifestJson);
            }
            catch (Exception ex) when (ex is InvalidOperationException or JsonException or YamlDotNet.Core.YamlException)
            {
                logger.LogError(ex, "应用包 {PackageId} 版本 {Version} 的 manifest 无法解析。",
                    version.PackageId, version.Version);
                throw BusinessErrorException.Conflict(
                    "app_package_manifest_corrupted",
                    "应用包 manifest 已损坏，无法校验；请重新发布该版本。");
            }

            var canonical = AppPackageManifestParser.Canonicalize(manifest);

            if (!string.Equals(canonical, version.ManifestJson, StringComparison.Ordinal))
            {
                logger.LogError("应用包 {PackageId} 版本 {Version} 的 manifest 不是规范化形式。",
                    version.PackageId, version.Version);
                throw BusinessErrorException.Conflict(
                    "app_package_manifest_corrupted",
                    "应用包 manifest 已损坏，无法校验；请重新发布该版本。");
            }

            if (!signer.Verify(canonical, version.Signature))
            {
                logger.LogError("应用包 {PackageId} 版本 {Version} 签名校验失败。",
                    version.PackageId, version.Version);
                throw BusinessErrorException.Conflict(
                    "app_package_signature_invalid",
                    "应用包签名校验失败；签名或密钥已变更，请重新发布该版本。");
            }
        }
    }

    private async Task<Dictionary<Guid, string>> CurrentVersionsAsync(
        IReadOnlyList<AppPackage> packages,
        CancellationToken cancellationToken)
    {
        var ids = packages
            .Where(x => x.CurrentVersionId is not null)
            .Select(x => x.CurrentVersionId!.Value)
            .ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var versions = await db.AppPackageVersions
            .AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Version, cancellationToken);

        return packages
            .Where(x => x.CurrentVersionId is not null && versions.ContainsKey(x.CurrentVersionId.Value))
            .ToDictionary(x => x.Id, x => versions[x.CurrentVersionId!.Value]);
    }

    private static AppPackageSummary ToSummary(
        AppPackage package,
        string? currentVersion,
        int versionCount,
        int deploymentCount)
        => new(
            package.Id,
            package.Slug,
            package.Name,
            package.Description,
            package.IconUrl,
            package.Source,
            package.System,
            currentVersion,
            versionCount,
            deploymentCount,
            package.UpdatedAt);

    private static string? Trim(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }
}
