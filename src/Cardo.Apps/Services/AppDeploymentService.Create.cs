using System.Text.Json;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Apps.Services;

public sealed partial class AppDeploymentService
{
    public async Task<AppDeploymentDetail> CreateAsync(
        CreateAppDeploymentRequest request,
        AppActor actor,
        CancellationToken cancellationToken)
    {
        var name = (request.Name ?? string.Empty).Trim();
        if (name.Length is < 2 or > 200)
        {
            throw BusinessErrorException.Invalid("invalid_name", "部署名称必须为 2-200 字符。");
        }

        if (await db.AppDeployments.AnyAsync(
                x => x.DeletedAt == null && x.EnvironmentId == envContext.EnvironmentId && x.Name == name,
                cancellationToken))
        {
            throw BusinessErrorException.Conflict("deployment_name_exists", $"部署名称 {name} 已存在。");
        }

        var (version, package, manifest) = await LoadVersionAsync(
            request.PackageVersionId, cancellationToken);

        var tags = (request.Tags ?? []).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToList();
        var placementTags = tags
            .Concat(manifest.Spec.Constraints.Tags)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var node = await placement.ResolveAsync(
            request.PlacementMode,
            request.NodeId,
            placementTags,
            manifest.Spec.Runtime,
            manifest.Spec.Constraints.Arch,
            cancellationToken);
        EnsureConstraints(manifest, node);
        await sandbox.ValidateAsync(node.Id, manifest, excludeDeploymentId: null, cancellationToken);

        var deploymentId = Guid.CreateVersion7();
        var deployment = new AppDeployment
        {
            Id = deploymentId,
            EnvironmentId = envContext.EnvironmentId,
            Name = name,
            PackageId = package.Id,
            NodeId = node.Id,
            PlacementMode = request.PlacementMode,
            RuntimeKey = deploymentId.ToString("N")[^12..],
            PlacementTags = JsonSerializer.Serialize(tags),
            Status = AppDeploymentStatuses.PendingApproval,
            Health = AppDeploymentHealths.Unknown,
            CreatedByUserId = actor.Id,
            CreatedByName = actor.Name,
            CreatedAt = clock.UtcNow,
            UpdatedAt = clock.UtcNow,
        };

        var prepared = planner.PrepareNew(
            deployment,
            version,
            manifest,
            number: 1,
            reason: AppOperationActions.Install,
            sourceRevisionId: null,
            request.Config,
            request.Secrets,
            request.Ports,
            previousConfig: null,
            previousSecrets: null,
            previousPorts: null,
            actor,
            clock.UtcNow,
            resourceRequests: request.Resources,
            previousResources: null);

        await planner.EnsureDependenciesAsync(manifest, node.Id, package.Id, cancellationToken);
        await planner.EnsurePortsAvailableAsync(node.Id, prepared.Ports, null, cancellationToken);

        deployment.TargetRevisionId = prepared.Revision.Id;
        var requiresApproval = manifest.Metadata.System
                               || (envContext.IsResolved && envContext.RequireApprovalForDeploy);
        deployment.Status = requiresApproval
            ? AppDeploymentStatuses.PendingApproval
            : AppDeploymentStatuses.Deploying;

        var operation = new AppDeploymentOperation
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deployment.Id,
            RevisionId = prepared.Revision.Id,
            Action = AppOperationActions.Install,
            Status = requiresApproval ? AppOperationStatuses.PendingApproval : AppOperationStatuses.Queued,
            RequestedByUserId = actor.Id,
            RequestedByName = actor.Name,
            ExpiresAt = requiresApproval ? clock.UtcNow.AddHours(options.Value.ApprovalExpiryHours) : null,
            CreatedAt = clock.UtcNow,
        };

        db.AppDeployments.Add(deployment);
        db.AppDeploymentRevisions.Add(prepared.Revision);
        db.AppDeploymentPorts.AddRange(prepared.Ports);
        db.AppDeploymentOperations.Add(operation);

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "app.deployment.created",
                actor.Id,
                actor.Name,
                "app_deployment",
                deployment.Id.ToString(),
                JsonSerializer.Serialize(new
                {
                    deployment.Name,
                    package.Slug,
                    Version = version.Version,
                    node = node.Name,
                    operation = operation.Status,
                }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        if (operation.Status == AppOperationStatuses.Queued)
        {
            await TryDispatchAsync(deployment.NodeId, cancellationToken);
        }

        return await GetAsync(deployment.Id, cancellationToken);
    }

    private async Task<(AppPackageVersion Version, AppPackage Package, AppPackageManifest Manifest)>
        LoadVersionAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var verified = await verifier.LoadAsync(versionId, cancellationToken);
        if (verified.Package.DeletedAt is not null)
        {
            throw BusinessErrorException.NotFound("应用包");
        }

        return (verified.Version, verified.Package, verified.Manifest);
    }
}
