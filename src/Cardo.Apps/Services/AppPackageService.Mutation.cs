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
            .AnyAsync(
                x => x.PackageId == id && x.DeletedAt == null && x.Status != AppDeploymentStatuses.Removed,
                cancellationToken);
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
}
