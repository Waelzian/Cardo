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

public sealed partial class AppPackageService
{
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
        else if (package.System != manifest.Metadata.System)
        {
            throw BusinessErrorException.Conflict(
                "system_flag_immutable",
                "已有应用包的系统应用标记不可通过新版本修改；请先确认现有部署的审批策略。");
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
