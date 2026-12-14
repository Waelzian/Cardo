using System.Text.Json;
using System.Text.RegularExpressions;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Apps.Services;

/// <summary>
/// 自由部署：把结构化表单编译成 cardo.dev/v1 manifest，登记为 freeform 包版本后走统一部署流程。
/// 另存为应用商店包时复用该包版本的 manifest，只覆盖元数据。
/// </summary>
public sealed class FreeformDeploymentService(
    CardoDbContext db,
    AppPackageService packages,
    AppDeploymentService deployments)
{
    private static readonly Regex SlugRegex = new("^[a-z0-9][a-z0-9-]{1,99}$", RegexOptions.CultureInvariant);

    public async Task<FreeformDeploymentResponse> CreateAsync(
        FreeformDeploymentRequest request,
        AppActor actor,
        CancellationToken cancellationToken)
    {
        var manifest = FreeformManifestBuilder.Build(request);

        var manifestJson = AppPackageManifestParser.Canonicalize(manifest);
        var detail = await packages.PublishFreeformAsync(
            manifestJson,
            "自由部署自动生成",
            actor,
            cancellationToken);

        var version = detail.Versions
            .OrderByDescending(x => x.PublishedAt)
            .First();

        var config = request.Config is { Count: > 0 } ? request.Config : null;
        var secrets = request.Secrets is { Count: > 0 } ? request.Secrets : null;

        var deployment = await deployments.CreateAsync(
            new CreateAppDeploymentRequest(
                request.Name.Trim(),
                version.Id,
                string.IsNullOrWhiteSpace(request.PlacementMode) ? "node" : request.PlacementMode,
                request.NodeId,
                null,
                config,
                secrets,
                (request.Ports ?? [])
                    .Select(x => new AppPortRequest("app", x.PortName, x.HostPort))
                    .ToList()),
            actor,
            cancellationToken);

        return new FreeformDeploymentResponse(
            deployment.Summary.Id,
            detail.Summary.Id,
            detail.Summary.Slug,
            version.Version,
            manifestJson);
    }

    /// <summary>把部署当前版本的 manifest 转成商店包；freeform 包由此“转正”。</summary>
    public async Task<AppPackageDetail> SaveAsPackageAsync(
        Guid deploymentId,
        SaveDeploymentAsPackageRequest request,
        AppActor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await db.AppDeployments
                             .AsNoTracking()
                             .FirstOrDefaultAsync(
                                 x => x.Id == deploymentId && x.DeletedAt == null,
                                 cancellationToken)
                         ?? throw BusinessErrorException.NotFound("应用部署");

        var package = await db.AppPackages
                          .AsNoTracking()
                          .FirstOrDefaultAsync(x => x.Id == deployment.PackageId, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("应用包");

        var version = package.CurrentVersionId is { } versionId
            ? await db.AppPackageVersions
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == versionId, cancellationToken)
            : null;
        version ??= await db.AppPackageVersions
            .AsNoTracking()
            .Where(x => x.PackageId == package.Id)
            .OrderByDescending(x => x.PublishedAt)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw BusinessErrorException.NotFound("应用包版本");

        var manifest = AppPackageManifestParser.Parse(version.ManifestJson);

        var slug = string.IsNullOrWhiteSpace(request.Slug)
            ? $"{manifest.Metadata.Slug}-{DateTime.UtcNow:MMddHHmm}"
            : request.Slug.Trim().ToLowerInvariant();

        if (!SlugRegex.IsMatch(slug))
        {
            throw BusinessErrorException.InvalidField(
                "slug_invalid",
                "slug",
                "标识只能是小写字母、数字与连字符，长度 2-100。");
        }

        manifest.Metadata.Slug = slug;
        manifest.Metadata.Name = string.IsNullOrWhiteSpace(request.Name)
            ? manifest.Metadata.Name
            : request.Name.Trim();
        manifest.Metadata.Version = string.IsNullOrWhiteSpace(request.Version)
            ? BumpVersion(manifest.Metadata.Version)
            : request.Version.Trim();
        manifest.Metadata.Description = string.IsNullOrWhiteSpace(request.Description)
            ? manifest.Metadata.Description
            : request.Description.Trim();

        var detail = await packages.PublishAsync(
            new AppPackagePublishRequest(
                AppPackageManifestParser.Canonicalize(manifest),
                request.ReleaseNotes),
            actor,
            cancellationToken);

        return detail;
    }

    private static string BumpVersion(string version)
        => NuGet.Versioning.NuGetVersion.TryParse(version, out var parsed)
            ? parsed.Minor == int.MaxValue
                ? version
                : new NuGet.Versioning.NuGetVersion(parsed.Major, parsed.Minor + 1, 0).ToNormalizedString()
            : "1.0.0";

}
