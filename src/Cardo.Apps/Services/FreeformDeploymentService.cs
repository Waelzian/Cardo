using System.Text.Json;
using System.Text.RegularExpressions;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared;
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
    AppDeploymentService deployments,
    AppPackageVersionVerifier verifier,
    IEnvironmentContext envContext)
{
    private static readonly Regex SlugRegex = new("^[a-z0-9][a-z0-9-]{1,80}$", RegexOptions.CultureInvariant);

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

        AppDeploymentDetail deployment;
        try
        {
            deployment = await deployments.CreateAsync(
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
        }
        catch
        {
            await DeleteOrphanFreeformPackageAsync(detail.Summary.Id, version.Id, cancellationToken);
            throw;
        }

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
                                 x => x.Id == deploymentId
                                      && x.DeletedAt == null
                                      && x.EnvironmentId == envContext.EnvironmentId,
                                 cancellationToken)
                         ?? throw BusinessErrorException.NotFound("应用部署");

        var revisionId = deployment.TargetRevisionId ?? deployment.AppliedRevisionId
                         ?? throw BusinessErrorException.Conflict(
                             "deployment_not_applied",
                             "部署没有可另存的应用修订。");
        var revision = await db.AppDeploymentRevisions
                           .AsNoTracking()
                           .FirstOrDefaultAsync(
                               x => x.Id == revisionId && x.DeploymentId == deployment.Id,
                               cancellationToken)
                       ?? throw BusinessErrorException.NotFound("部署修订");
        var version = await db.AppPackageVersions
                          .AsNoTracking()
                          .FirstOrDefaultAsync(x => x.Id == revision.PackageVersionId, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("应用包版本");
        var verified = await verifier.LoadAsync(version.Id, cancellationToken);
        if (verified.Version.PackageId != deployment.PackageId)
        {
            throw BusinessErrorException.Conflict("package_mismatch", "部署引用的应用包版本不一致。");
        }

        var manifest = verified.Manifest;

        var slug = string.IsNullOrWhiteSpace(request.Slug)
            ? BuildDefaultSlug(manifest.Metadata.Slug)
            : request.Slug.Trim().ToLowerInvariant();

        if (!SlugRegex.IsMatch(slug))
        {
            throw BusinessErrorException.InvalidField(
                "slug_invalid",
                "slug",
                "标识只能是小写字母、数字与连字符，长度 2-81。");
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

    private async Task DeleteOrphanFreeformPackageAsync(
        Guid packageId,
        Guid versionId,
        CancellationToken cancellationToken)
    {
        var package = await db.AppPackages
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == packageId && x.Source == AppPackageSources.Freeform,
                cancellationToken);
        if (package is null || await db.AppDeployments.AnyAsync(x => x.PackageId == packageId, cancellationToken))
        {
            return;
        }

        await db.AppPackageVersions
            .Where(x => x.Id == versionId && x.PackageId == packageId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.AppPackages
            .Where(x => x.Id == packageId && x.Source == AppPackageSources.Freeform)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private static string BuildDefaultSlug(string baseSlug)
    {
        var stamp = DateTime.UtcNow.ToString("MMddHHmmss");
        var random = Guid.NewGuid().ToString("N")[..10];
        var suffix = $"-{stamp}-{random}";
        var trimmed = baseSlug.Trim('-');
        var maxBase = Math.Max(2, 81 - suffix.Length);
        if (trimmed.Length > maxBase)
        {
            trimmed = trimmed[..maxBase].TrimEnd('-');
        }

        if (trimmed.Length < 2)
        {
            trimmed = "app";
        }

        return trimmed + suffix;
    }

    private static string BumpVersion(string version)
        => NuGet.Versioning.NuGetVersion.TryParse(version, out var parsed)
            ? parsed.Minor == int.MaxValue
                ? version
                : new NuGet.Versioning.NuGetVersion(parsed.Major, parsed.Minor + 1, 0).ToNormalizedString()
            : "1.0.0";

}
