using System.Text.Json;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NuGet.Versioning;

namespace Cardo.Apps.Services;

public sealed partial class AppDeploymentOperationsService
{
    private async Task<(AppDeploymentRevision Revision, IReadOnlyList<AppDeploymentPort> Ports)>
        BuildUpgradeAsync(
            AppDeployment deployment,
            AppDeploymentRevision? target,
            AppDeploymentOperationRequest request,
            int number,
            AppActor actor,
            CancellationToken cancellationToken)
    {
        if (request.PackageVersionId is null)
        {
            throw BusinessErrorException.Invalid("version_required", "升级必须指定目标应用包版本。");
        }

        var verified = await verifier.LoadAsync(request.PackageVersionId.Value, cancellationToken);
        if (verified.Version.PackageId != deployment.PackageId || verified.Package.DeletedAt is not null)
        {
            throw BusinessErrorException.Invalid("invalid_version", "目标版本不属于该应用包。");
        }

        var version = verified.Version;
        var manifest = verified.Manifest;
        var targetVersion = target is null
            ? null
            : await db.AppPackageVersions
                .AsNoTracking()
                .Where(x => x.Id == target.PackageVersionId)
                .Select(x => x.Version)
                .FirstAsync(cancellationToken);

        if (targetVersion is not null
            && SemanticVersion.TryParse(targetVersion, out var current)
            && SemanticVersion.TryParse(version.Version, out var next)
            && next == current)
        {
            throw BusinessErrorException.Conflict("same_version", "目标版本与当前版本相同。");
        }

        var node = await LoadNodeAsync(deployment, cancellationToken);
        EnsureManifestOnNode(manifest, node);
        await sandbox.ValidateAsync(deployment.NodeId, manifest, deployment.Id, cancellationToken);
        await planner.EnsureDependenciesAsync(manifest, deployment.NodeId, deployment.PackageId, cancellationToken);

        var (previousConfig, previousSecrets, previousPorts, previousResources) =
            await PreviousInputsAsync(target, cancellationToken);

        var prepared = planner.PrepareNew(
            deployment,
            version,
            manifest,
            number,
            AppOperationActions.Upgrade,
            null,
            request.Config,
            request.Secrets,
            request.Ports,
            previousConfig,
            previousSecrets,
            previousPorts,
            actor,
            clock.UtcNow,
            request.Resources,
            previousResources);

        return (prepared.Revision, prepared.Ports);
    }

    private async Task<(AppDeploymentRevision Revision, IReadOnlyList<AppDeploymentPort> Ports)>
        BuildReconfigureAsync(
            AppDeployment deployment,
            AppDeploymentRevision? target,
            AppDeploymentOperationRequest request,
            int number,
            AppActor actor,
            CancellationToken cancellationToken)
    {
        if (target is null)
        {
            throw BusinessErrorException.Conflict("no_target_revision", "部署没有目标修订，无法修改配置。");
        }

        var verified = await verifier.LoadAsync(target.PackageVersionId, cancellationToken);
        if (verified.Version.PackageId != deployment.PackageId || verified.Package.DeletedAt is not null)
        {
            throw BusinessErrorException.Invalid("invalid_version", "目标版本不属于该应用包。");
        }

        var version = verified.Version;
        var manifest = verified.Manifest;
        var node = await LoadNodeAsync(deployment, cancellationToken);
        EnsureManifestOnNode(manifest, node);
        await sandbox.ValidateAsync(deployment.NodeId, manifest, deployment.Id, cancellationToken);
        await planner.EnsureDependenciesAsync(manifest, deployment.NodeId, deployment.PackageId, cancellationToken);
        var (previousConfig, previousSecrets, previousPorts, previousResources) =
            await PreviousInputsAsync(target, cancellationToken);

        var prepared = planner.PrepareNew(
            deployment,
            version,
            manifest,
            number,
            AppOperationActions.Reconfigure,
            null,
            request.Config,
            request.Secrets,
            request.Ports,
            previousConfig,
            previousSecrets,
            previousPorts,
            actor,
            clock.UtcNow,
            request.Resources,
            previousResources);

        return (prepared.Revision, prepared.Ports);
    }

    private async Task<(AppDeploymentRevision Revision, IReadOnlyList<AppDeploymentPort> Ports)>
        BuildRollbackAsync(
            AppDeployment deployment,
            AppDeploymentOperationRequest request,
            int number,
            AppActor actor,
            CancellationToken cancellationToken)
    {
        if (request.TargetRevisionId is null)
        {
            throw BusinessErrorException.Invalid("revision_required", "回滚必须指定目标修订。");
        }

        var source = await db.AppDeploymentRevisions
                         .AsNoTracking()
                         .FirstOrDefaultAsync(
                             x => x.Id == request.TargetRevisionId.Value
                                  && x.DeploymentId == deployment.Id,
                             cancellationToken)
                     ?? throw BusinessErrorException.NotFound("目标修订");

        var verified = await verifier.LoadAsync(source.PackageVersionId, cancellationToken);
        if (verified.Version.PackageId != deployment.PackageId || verified.Package.DeletedAt is not null)
        {
            throw BusinessErrorException.Invalid("invalid_version", "目标版本不属于该应用包。");
        }

        var version = verified.Version;
        var manifest = verified.Manifest;
        var node = await LoadNodeAsync(deployment, cancellationToken);
        EnsureManifestOnNode(manifest, node);
        await sandbox.ValidateAsync(deployment.NodeId, manifest, deployment.Id, cancellationToken);
        await planner.EnsureDependenciesAsync(manifest, deployment.NodeId, deployment.PackageId, cancellationToken);

        var prepared = planner.PrepareRollback(
            deployment,
            source,
            version,
            manifest,
            number,
            actor,
            clock.UtcNow);

        return (prepared.Revision, prepared.Ports);
    }

    private async Task<(IReadOnlyDictionary<string, string> Config,
            IReadOnlyDictionary<string, string> Secrets,
            IReadOnlyList<AppPortAssignment> Ports,
            IReadOnlyList<AppContainerResourceOverride> Resources)>
        PreviousInputsAsync(
            AppDeploymentRevision? target,
            CancellationToken cancellationToken)
    {
        if (target is null)
        {
            return (
                new Dictionary<string, string>(),
                new Dictionary<string, string>(),
                [],
                []);
        }

        var secrets = target.SecretsCiphertext.Length == 0
            ? new Dictionary<string, string>()
            : planner.UnprotectSecrets(target.SecretsCiphertext);
        return (
            AppDeploymentPlanner.DeserializeMap(target.ConfigJson),
            secrets,
            AppDeploymentPlanner.PortsFromRevision(target),
            AppDeploymentPlanner.ResourcesFromRevision(target));
    }
}
