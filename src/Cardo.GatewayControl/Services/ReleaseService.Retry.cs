using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.GatewayControl.Services;

public sealed partial class ReleaseService
{
    public async Task<ReleaseSummary> RetryAsync(
        Guid deploymentId,
        Guid releaseId,
        RetryReleaseRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var original = await db.GatewayReleases
                           .FirstOrDefaultAsync(
                               x => x.Id == releaseId && x.DeploymentId == deploymentId,
                               cancellationToken)
                       ?? throw BusinessErrorException.NotFound("发布");

        if (envContext.IsResolved && !envContext.IsPlatformAdmin && original.ScopeEnvironmentId != envContext.EnvironmentId)
        {
            throw BusinessErrorException.Forbidden("release_environment_forbidden", "只能重试当前环境发起的发布。");
        }

        if (original.Status is not (ReleaseStatuses.Blocked
            or ReleaseStatuses.Inconsistent
            or ReleaseStatuses.RolledBack
            or ReleaseStatuses.Cancelled))
        {
            throw BusinessErrorException.Conflict(
                "release_not_retryable",
                "只有失败、阻断、回滚或取消的发布可以重试。");
        }

        if (original.SnapshotId is not { } snapshotId)
        {
            throw BusinessErrorException.Conflict("no_snapshot", "原发布没有可重试的快照。");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            [CardoAdvisoryLocks.ForDeployment(deploymentId)],
            cancellationToken);

        await EnsureNoActiveReleaseAsync(deploymentId, cancellationToken);

        var deployment = await db.GatewayDeployments
            .AsNoTracking()
            .FirstAsync(x => x.Id == deploymentId, cancellationToken);

        var snapshotVersion = await db.ConfigSnapshots
            .Where(x => x.Id == snapshotId)
            .Select(x => (long?)x.Version)
            .FirstOrDefaultAsync(cancellationToken);

        var now = clock.UtcNow;
        var retry = new GatewayRelease
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            SnapshotId = snapshotId,
            Version = snapshotVersion ?? original.Version,
            Status = ReleaseStatuses.Queued,
            Source = original.Source,
            Scope = original.Scope,
            ScopeEnvironmentId = original.ScopeEnvironmentId,
            RetryOf = original.Id,
            PreviousReleaseId = deployment.AppliedReleaseId,
            ChangeCount = 0,
            Diff = JsonSerializer.Serialize(new { type = "retry", of = original.Id }),
            Validation = "{}",
            Note = GatewayValidation.OptionalText(
                request.Note ?? $"重试发布 {original.Id}",
                500,
                "重试说明"),
            CreatedAt = now,
            CreatedBy = actor.Id,
            CreatedByName = actor.Name,
        };

        db.GatewayReleases.Add(retry);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.release.retried",
            actor.Id,
            actor.Name,
            "gateway_release",
            retry.Id.ToString(),
            JsonSerializer.Serialize(new { deployment_id = deploymentId, retry_of = original.Id }),
            actor.IpAddress,
            cancellationToken);

        return ToSummary(retry);
    }

    public async Task<ReleaseSummary> FinalizeAsync(
        Guid deploymentId,
        Guid releaseId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var release = await db.GatewayReleases
                          .Include(x => x.Steps)
                          .FirstOrDefaultAsync(
                              x => x.Id == releaseId && x.DeploymentId == deploymentId,
                              cancellationToken)
                      ?? throw BusinessErrorException.NotFound("发布");

        if (release.Status != ReleaseStatuses.Inconsistent || release.SnapshotId is null)
        {
            throw BusinessErrorException.Conflict(
                "finalize_not_allowed",
                "只有数据面已生效但收尾失败的发布可以重试收尾。");
        }

        var failedBeforeFinalize = release.Steps.Any(x =>
            x.Phase is ReleaseStepPhases.Apply or ReleaseStepPhases.Verify
            && !string.IsNullOrEmpty(x.Error)
            && !string.Equals(x.Error, ReleaseStepNotes.ConfirmedAfterUnknown, StringComparison.Ordinal));

        if (failedBeforeFinalize || !release.Steps.Any(x => x.Phase == ReleaseStepPhases.Verify))
        {
            throw BusinessErrorException.Conflict(
                "finalize_not_allowed",
                "该发布的 apply 或读回验证未完成，不能只重跑收尾。");
        }

        using (var scope = scopeFactory.CreateScope())
        {
            var finalizer = scope.ServiceProvider.GetRequiredService<ReleaseFinalizer>();
            var outcome = await finalizer.FinalizeWithRetryAsync(releaseId, cancellationToken);

            if (!outcome.Success)
            {
                throw BusinessErrorException.Conflict(
                    "finalize_failed",
                    $"收尾仍失败：{outcome.Error ?? "未知原因"}。");
            }
        }

        await audit.WriteAsync(
            "gateway.release.finalized",
            actor.Id,
            actor.Name,
            "gateway_release",
            releaseId.ToString(),
            JsonSerializer.Serialize(new { deployment_id = deploymentId }),
            actor.IpAddress,
            cancellationToken);

        var refreshed = await db.GatewayReleases
            .AsNoTracking()
            .FirstAsync(x => x.Id == releaseId, cancellationToken);

        return ToSummary(refreshed);
    }
}
