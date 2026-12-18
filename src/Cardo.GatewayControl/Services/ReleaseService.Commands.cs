using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class ReleaseService
{
    public async Task<ReleaseSummary> CreateAsync(
        Guid deploymentId,
        CreateReleaseRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        var compiled = await compilation.CompileAsync(deploymentId, cancellationToken);

        if (compiled.Blocking.Count > 0)
        {
            throw BusinessErrorException.Invalid(
                "validation_failed",
                $"预检未通过：{compiled.Blocking[0].Message}");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            [CardoAdvisoryLocks.ForDeployment(deploymentId)],
            cancellationToken);

        await EnsureNoActiveReleaseAsync(deploymentId, cancellationToken);
        await EnsureHasChangesAsync(deploymentId, compiled, cancellationToken);

        var version = (await db.ConfigSnapshots
            .Where(x => x.DeploymentId == deploymentId)
            .MaxAsync(x => (long?)x.Version, cancellationToken) ?? 0) + 1;

        var now = clock.UtcNow;
        var snapshot = BuildSnapshot(deploymentId, version, SnapshotSources.Publish, compiled, now, actor.Id);
        db.ConfigSnapshots.Add(snapshot);

        var diff = await changesets.FreezeAsync(deploymentId, compiled.Baseline, cancellationToken);

        var release = new GatewayRelease
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            SnapshotId = snapshot.Id,
            Version = version,
            Status = ReleaseStatuses.Queued,
            Source = SnapshotSources.Publish,
            Scope = ReleaseScopes.Full,
            ScopeEnvironmentId = envContext.IsResolved ? envContext.EnvironmentId : null,
            PreviousReleaseId = deployment.AppliedReleaseId,
            ChangeCount = diff.Count,
            Diff = JsonSerializer.Serialize(new { items = diff }, JsonWeb),
            Validation = JsonSerializer.Serialize(new
            {
                blocking = Array.Empty<object>(),
                warnings = compiled.Warnings,
            }),
            Note = GatewayValidation.OptionalText(request.Note, 500, "发布说明"),
            CreatedAt = now,
            CreatedBy = actor.Id,
            CreatedByName = actor.Name,
        };

        db.GatewayReleases.Add(release);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.release.requested",
            actor.Id,
            actor.Name,
            "gateway_release",
            release.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                deployment_id = deploymentId,
                version,
                change_count = release.ChangeCount,
            }),
            actor.IpAddress,
            cancellationToken);

        return ToSummary(release);
    }

    public async Task<ReleaseSummary> RollbackAsync(
        Guid deploymentId,
        Guid targetReleaseId,
        RollbackRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        var target = await db.GatewayReleases
                         .FirstOrDefaultAsync(
                             x => x.Id == targetReleaseId && x.DeploymentId == deploymentId,
                             cancellationToken)
                     ?? throw BusinessErrorException.NotFound("目标发布");

        if (target.Status != ReleaseStatuses.Converged || target.SnapshotId is null)
        {
            throw BusinessErrorException.Conflict(
                "invalid_rollback_target",
                "只有曾经收敛的发布可以作为回滚目标。");
        }

        if (target.Scope != ReleaseScopes.Full)
        {
            throw BusinessErrorException.Conflict(
                "invalid_rollback_target",
                "只有全量收敛快照可以作为回滚目标；系统发布只覆盖证书或凭据。");
        }

        if (envContext.IsResolved
            && !envContext.IsPlatformAdmin
            && target.ScopeEnvironmentId != envContext.EnvironmentId)
        {
            throw BusinessErrorException.Forbidden("release_environment_forbidden", "只能回滚当前环境发起的发布。");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            [CardoAdvisoryLocks.ForDeployment(deploymentId)],
            cancellationToken);

        await EnsureNoActiveReleaseAsync(deploymentId, cancellationToken);

        var currentApplied = deployment.AppliedReleaseId is { } appliedId
            ? await db.GatewayReleases
                .Where(x => x.Id == appliedId)
                .Select(x => new { x.Version, x.SnapshotId })
                .FirstOrDefaultAsync(cancellationToken)
            : null;
        var current = currentApplied?.Version;
        var now = clock.UtcNow;
        Guid? rollbackEnvId = envContext.IsResolved ? target.ScopeEnvironmentId ?? envContext.EnvironmentId : target.ScopeEnvironmentId;
        var rollbackSnapshotId = target.SnapshotId.Value;
        var rollbackVersion = target.Version;

        if (envContext.IsResolved && rollbackEnvId is { } envId)
        {
            var merged = await GatewayScopedCompilationHelper.BuildRollbackAsync(
                db, protector, target.SnapshotId.Value, currentApplied?.SnapshotId, envId, envContext.IsPlatformAdmin, cancellationToken);
            var nextVersion = (await db.ConfigSnapshots.Where(x => x.DeploymentId == deploymentId).MaxAsync(x => (long?)x.Version, cancellationToken) ?? 0) + 1;
            var mergedSnapshot = BuildSnapshot(deploymentId, nextVersion, SnapshotSources.Rollback, merged, now, actor.Id);
            db.ConfigSnapshots.Add(mergedSnapshot);
            rollbackSnapshotId = mergedSnapshot.Id;
            rollbackVersion = nextVersion;
        }

        var release = new GatewayRelease
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            SnapshotId = rollbackSnapshotId,
            Version = rollbackVersion,
            Status = ReleaseStatuses.Queued,
            Source = SnapshotSources.Rollback,
            Scope = ReleaseScopes.Full,
            ScopeEnvironmentId = rollbackEnvId,
            TargetReleaseId = target.Id,
            PreviousReleaseId = deployment.AppliedReleaseId,
            ChangeCount = 0,
            Diff = JsonSerializer.Serialize(new
            {
                type = "rollback",
                fromVersion = current,
                toVersion = target.Version,
            }),
            Validation = "{}",
            Note = GatewayValidation.OptionalText(request.Note, 500, "回滚说明"),
            CreatedAt = now,
            CreatedBy = actor.Id,
            CreatedByName = actor.Name,
        };

        db.GatewayReleases.Add(release);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.release.rollback_requested",
            actor.Id,
            actor.Name,
            "gateway_release",
            release.Id.ToString(),
            JsonSerializer.Serialize(new { deployment_id = deploymentId, target_release_id = target.Id }),
            actor.IpAddress,
            cancellationToken);

        return ToSummary(release);
    }

    public async Task<ReleaseSummary> CancelAsync(
        Guid deploymentId,
        Guid releaseId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var release = await db.GatewayReleases
                          .FirstOrDefaultAsync(
                              x => x.Id == releaseId && x.DeploymentId == deploymentId,
                              cancellationToken)
                      ?? throw BusinessErrorException.NotFound("发布");

        await deployments.FindAsync(deploymentId, cancellationToken);
        if (envContext.IsResolved && !envContext.IsPlatformAdmin && release.ScopeEnvironmentId != envContext.EnvironmentId)
        {
            throw BusinessErrorException.Forbidden("release_environment_forbidden", "只能取消当前环境发起的发布。");
        }

        if (release.Status == ReleaseStatuses.Queued)
        {
            release.Status = ReleaseStatuses.Cancelled;
            release.FailureSummary = "人工取消。";
            release.CompletedAt = clock.UtcNow;
        }
        else if (release.Status == ReleaseStatuses.Applying)
        {
            release.CancelRequestedAt ??= clock.UtcNow;
        }
        else
        {
            throw BusinessErrorException.Conflict(
                "release_not_cancellable",
                "只有排队中或执行中的发布可以取消。");
        }

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            release.Status == ReleaseStatuses.Cancelled
                ? "gateway.release.cancelled"
                : "gateway.release.cancel_requested",
            actor.Id,
            actor.Name,
            "gateway_release",
            release.Id.ToString(),
            JsonSerializer.Serialize(new { deployment_id = deploymentId, status = release.Status }),
            actor.IpAddress,
            cancellationToken);

        return ToSummary(release);
    }

    private ConfigSnapshot BuildSnapshot(
        Guid deploymentId, long version, string source, CompiledGateway compiled, DateTimeOffset now, Guid? createdBy)
    {
        var snapshot = new ConfigSnapshot
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            Version = version,
            Source = source,
            Hash = compiled.Hash,
            Baseline = compiled.Baseline,
            RoutePolicies = SerializePolicies(compiled.Policies),
            ResourceCount = compiled.AllResources.Count,
            CreatedAt = now,
            CreatedBy = createdBy,
        };
        foreach (var resource in compiled.AllResources)
        {
            snapshot.Resources.Add(new SnapshotResource
            {
                SnapshotId = snapshot.Id, Kind = resource.Kind, ResourceId = resource.ResourceId,
                Body = ResourceNormalizer.Serialize(resource.Body), Hash = resource.Hash,
                Dependencies = JsonSerializer.Serialize(resource.Dependencies),
            });
            foreach (var secret in resource.Secrets)
                db.SnapshotSecrets.Add(new SnapshotSecret
                {
                    Id = Guid.CreateVersion7(), SnapshotId = snapshot.Id, Kind = secret.Kind,
                    ResourceId = secret.ResourceId, FieldPath = secret.FieldPath,
                    Ciphertext = protector.ProtectPluginSecret(secret.Value),
                });
        }
        return snapshot;
    }
}
