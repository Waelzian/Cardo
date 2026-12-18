using System.Text.Json;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Shared;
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
    AppPackageVersionVerifier verifier,
    AppPackageSigningKeyService signingKeys,
    AuditEventWriter audit,
    IClock clock,
    IOptions<AppStoreOptions> options,
    IEnvironmentContext envContext,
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
            var term = EscapeLike(search.Trim());
            query = query.Where(x =>
                EF.Functions.ILike(x.Name, $"%{term}%", "\\")
                || EF.Functions.ILike(x.Slug, $"%{term}%", "\\"));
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
            .Where(x => x.DeletedAt == null && x.EnvironmentId == envContext.EnvironmentId && ids.Contains(x.PackageId))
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
            .Where(x => x.DeletedAt == null && x.Source != AppPackageSources.Freeform)
            .GroupBy(x => x.System)
            .Select(x => new { System = x.Key, Count = x.Count() })
            .ToListAsync(cancellationToken);
        var deployments = await db.AppDeployments
            .AsNoTracking()
            .CountAsync(
                x => x.DeletedAt == null
                     && x.EnvironmentId == envContext.EnvironmentId
                     && x.Status != AppDeploymentStatuses.Removed,
                cancellationToken);

        return new AppStoreSummary(
            packages.Sum(x => x.Count),
            packages.Where(x => x.System).Sum(x => x.Count),
            deployments);
    }

    public async Task<AppPackageDetail> GetAsync(Guid id, CancellationToken cancellationToken)
    {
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

        await verifier.VerifyAsync(current, cancellationToken);

        var deployments = await db.AppDeployments
            .AsNoTracking()
            .CountAsync(
                x => x.PackageId == id && x.DeletedAt == null && x.EnvironmentId == envContext.EnvironmentId,
                cancellationToken);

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

    public async Task<AppPackageVersionDetail> GetVersionAsync(
        Guid packageId,
        Guid versionId,
        CancellationToken cancellationToken)
    {
        _ = await db.AppPackages
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == packageId && x.DeletedAt == null, cancellationToken)
            ?? throw BusinessErrorException.NotFound("应用包");
        var version = await db.AppPackageVersions
                          .AsNoTracking()
                          .FirstOrDefaultAsync(
                              x => x.Id == versionId && x.PackageId == packageId,
                              cancellationToken)
                      ?? throw BusinessErrorException.NotFound("应用包版本");

        await verifier.VerifyAsync(version, cancellationToken);
        return new AppPackageVersionDetail(
            version.Id,
            version.Version,
            version.ManifestJson,
            version.ManifestSha256,
            version.ReleaseNotes,
            version.PublishedAt);
    }

    public async Task<AppSigningKeyResponse> GetSigningKeyAsync(CancellationToken cancellationToken)
    {
        var signer = await signingKeys.GetAsync(cancellationToken);
        using (signer)
        {
            return new AppSigningKeyResponse(signer.PublicKeyBase64);
        }
    }

    private static string EscapeLike(string term)
        => term.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
}
