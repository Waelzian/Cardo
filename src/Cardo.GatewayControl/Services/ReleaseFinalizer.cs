using System.Security.Cryptography;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Security;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

public sealed record FinalizeOutcome(bool Success, string? Error);

/// <summary>
/// 发布收尾：数据面已 apply+verify 后，重新读回并持久化观测、切换 route_policies、
/// 推进 applied_release_id 与状态。失败可重复调用（幂等）。
/// </summary>
public sealed class ReleaseFinalizer(
    CardoDbContext db,
    DeploymentCredentialStore credentials,
    IGatewayAdminEndpointSelector adminEndpoints,
    ApisixObservedReader observedReader,
    PluginPolicyService pluginPolicies,
    ReleaseSnapshotLoader loader,
    ReleaseApplier applier,
    RoutePolicySwitcher policies,
    SecretScrubber scrubber,
    IClock clock,
    ILogger<ReleaseFinalizer> logger)
{
    private static readonly TimeSpan[] RetryDelays =
        [TimeSpan.FromMilliseconds(300), TimeSpan.FromSeconds(1)];

    public async Task<FinalizeOutcome> FinalizeWithRetryAsync(
        Guid releaseId,
        CancellationToken cancellationToken)
    {
        FinalizeOutcome outcome = new(false, "收尾未执行。");

        for (var attempt = 0; attempt <= RetryDelays.Length; attempt++)
        {
            try
            {
                outcome = await FinalizeOnceAsync(releaseId, cancellationToken);

                if (outcome.Success)
                {
                    return outcome;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "发布 {ReleaseId} 收尾失败（第 {Attempt} 次）。", releaseId, attempt + 1);
                outcome = new FinalizeOutcome(false, scrubber.ScrubAndTruncate(ex.Message));
                db.ChangeTracker.Clear();
            }

            if (attempt >= RetryDelays.Length)
            {
                break;
            }

            await Task.Delay(RetryDelays[attempt], cancellationToken);
        }

        return outcome;
    }

    private async Task<FinalizeOutcome> FinalizeOnceAsync(Guid releaseId, CancellationToken cancellationToken)
    {
        var release = await db.GatewayReleases
            .FirstOrDefaultAsync(x => x.Id == releaseId, cancellationToken);

        if (release?.SnapshotId is not { } snapshotId)
        {
            return new FinalizeOutcome(false, "发布或快照不存在。");
        }

        var snapshot = await db.ConfigSnapshots
            .FirstOrDefaultAsync(x => x.Id == snapshotId, cancellationToken);

        if (snapshot is null)
        {
            return new FinalizeOutcome(false, "发布快照不存在。");
        }

        var deployment = await db.GatewayDeployments
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == release.DeploymentId && x.DeletedAt == null, cancellationToken);

        if (deployment is null)
        {
            return new FinalizeOutcome(false, "网关实例已下线。");
        }

        var keys = await credentials.FindAsync(release.DeploymentId, cancellationToken);

        if (keys is null)
        {
            return new FinalizeOutcome(false, "缺少部署凭据或无法解密。");
        }

        var desired = await loader.LoadDesiredAsync(snapshot, release.Scope, cancellationToken);

        if (desired is null)
        {
            return new FinalizeOutcome(false, "快照资源无法解析。");
        }

        var connection = new ApisixConnection(
            await adminEndpoints.ResolveAsync(deployment, cancellationToken),
            keys.AdminKey,
            keys.ViewerKey);
        var schemas = await pluginPolicies.GetSchemaSetAsync(release.DeploymentId, cancellationToken);
        var observed = await observedReader.ReadAsync(connection, release.DeploymentId, schemas, cancellationToken);

        var bodies = new Dictionary<string, System.Text.Json.Nodes.JsonNode>(StringComparer.Ordinal);
        var indexes = new Dictionary<string, long?>(StringComparer.Ordinal);

        foreach (var resource in desired)
        {
            var key = ApisixObservedReader.Key(resource.Kind, resource.ResourceId);

            if (observed.TryGetValue(key, out var state))
            {
                bodies[key] = state.Body;
                indexes[key] = state.ModifiedIndex;
            }
        }

        await applier.PersistObservedAsync(
            release.DeploymentId,
            release.Scope,
            desired,
            bodies,
            indexes,
            cancellationToken);

        if (release.Scope == ReleaseScopes.Full)
        {
            await policies.SwitchAsync(release.DeploymentId, snapshot.RoutePolicies, cancellationToken);
        }

        var now = clock.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.GatewayReleases
            .Where(x => x.Id == releaseId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.Status, ReleaseStatuses.Converged)
                    .SetProperty(x => x.FailureSummary, (string?)null)
                    .SetProperty(x => x.CompletedAt, now),
                cancellationToken);

        await db.GatewayDeployments
            .Where(x => x.Id == release.DeploymentId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.AppliedReleaseId, releaseId)
                    .SetProperty(x => x.TargetReleaseId, releaseId)
                    .SetProperty(x => x.UpdatedAt, now),
                cancellationToken);

        db.ReleaseSteps.Add(new ReleaseStep
        {
            Id = Guid.CreateVersion7(),
            ReleaseId = releaseId,
            Sequence = await NextStepSequenceAsync(releaseId, cancellationToken),
            Phase = ReleaseStepPhases.Finalize,
            Action = "finalize",
            Kind = "release",
            ResourceId = releaseId.ToString(),
            StartedAt = now,
            CompletedAt = now,
        });

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new FinalizeOutcome(true, null);
    }

    private async Task<int> NextStepSequenceAsync(Guid releaseId, CancellationToken cancellationToken)
    {
        var max = await db.ReleaseSteps
            .Where(x => x.ReleaseId == releaseId)
            .MaxAsync(x => (int?)x.Sequence, cancellationToken);

        return (max ?? 0) + 1;
    }

    /// <summary>收尾失败时尽力写一条 finalize 步骤；数据库不可用则放弃。</summary>
    public async Task RecordFailureAsync(
        Guid releaseId,
        string error,
        CancellationToken cancellationToken)
    {
        try
        {
            db.ReleaseSteps.Add(new ReleaseStep
            {
                Id = Guid.CreateVersion7(),
                ReleaseId = releaseId,
                Sequence = await NextStepSequenceAsync(releaseId, cancellationToken),
                Phase = ReleaseStepPhases.Finalize,
                Action = "finalize",
                Kind = "release",
                ResourceId = releaseId.ToString(),
                Error = scrubber.ScrubAndTruncate(error),
                StartedAt = clock.UtcNow,
                CompletedAt = clock.UtcNow,
            });

            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "记录发布 {ReleaseId} 收尾失败步骤时出错。", releaseId);
        }
    }
}
