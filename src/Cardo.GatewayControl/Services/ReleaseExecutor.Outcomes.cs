using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Security;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

public sealed partial class ReleaseExecutor
{
    private async Task FailAndCompensateAsync(
        GatewayRelease release,
        IReadOnlyList<ReleaseStep> executed,
        ApisixConnection connection,
        PluginSchemaSet schemas,
        int sequenceStart,
        string error,
        bool cancelled,
        CancellationToken cancellationToken)
    {
        var compensated = await compensation.CompensateAsync(
            release,
            executed,
            connection,
            schemas,
            sequenceStart,
            cancellationToken);

        release.FailureSummary = scrubber.ScrubAndTruncate(error);
        release.CompletedAt = clock.UtcNow;

        if (compensated)
        {
            release.Status = cancelled ? ReleaseStatuses.Cancelled : ReleaseStatuses.RolledBack;
            await ResetTargetAsync(release, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await WriteAuditAsync(
                cancelled ? "gateway.release.cancelled" : "gateway.release.rolled_back",
                release,
                cancellationToken);
            return;
        }

        release.Status = ReleaseStatuses.Inconsistent;
        await ResetTargetAsync(release, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.release.inconsistent", release, cancellationToken);
    }

    private async Task BlockAsync(
        GatewayRelease release,
        IReadOnlyList<CompileIssue> issues,
        IReadOnlyList<string> warnings,
        CancellationToken cancellationToken)
    {
        release.Status = ReleaseStatuses.Blocked;
        release.FailureSummary = scrubber.ScrubAndTruncate(
            issues.FirstOrDefault()?.Message ?? "远程预检未通过。");
        release.Validation = JsonSerializer.Serialize(new
        {
            blocking = issues.Select(x => new { code = x.Code, message = x.Message, kind = x.Kind, resourceId = x.ResourceId }),
            warnings,
        });
        release.CompletedAt = clock.UtcNow;
        await ResetTargetAsync(release, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.release.blocked", release, cancellationToken);
    }

    private async Task InconsistentAsync(
        GatewayRelease release,
        string error,
        bool resetTarget,
        CancellationToken cancellationToken)
        => await MarkInconsistentAsync(release, error, resetTarget, cancellationToken);

    private async Task MarkInconsistentAsync(
        GatewayRelease release,
        string error,
        bool resetTarget,
        CancellationToken cancellationToken)
    {
        release.Status = ReleaseStatuses.Inconsistent;
        release.FailureSummary = scrubber.ScrubAndTruncate(error);
        release.CompletedAt = clock.UtcNow;

        if (resetTarget)
        {
            await ResetTargetAsync(release, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.release.inconsistent", release, cancellationToken);
    }

    private async Task<FinalizeOutcome> FinalizeWithScopeAsync(Guid releaseId, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var finalizer = scope.ServiceProvider.GetRequiredService<ReleaseFinalizer>();
        return await finalizer.FinalizeWithRetryAsync(releaseId, cancellationToken);
    }

    private async Task RecordFinalizeFailureWithScopeAsync(
        Guid releaseId,
        string error,
        CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var finalizer = scope.ServiceProvider.GetRequiredService<ReleaseFinalizer>();
            await finalizer.RecordFailureAsync(releaseId, error, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "记录发布 {ReleaseId} 收尾失败步骤时出错。", releaseId);
        }
    }

    private Task SetTargetAsync(Guid deploymentId, Guid releaseId, CancellationToken cancellationToken)
        => db.GatewayDeployments
            .Where(x => x.Id == deploymentId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.TargetReleaseId, releaseId)
                    .SetProperty(x => x.UpdatedAt, clock.UtcNow),
                cancellationToken);

    private Task ResetTargetAsync(GatewayRelease release, CancellationToken cancellationToken)
        => db.GatewayDeployments
            .Where(x => x.Id == release.DeploymentId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.TargetReleaseId, x => x.AppliedReleaseId)
                    .SetProperty(x => x.UpdatedAt, clock.UtcNow),
                cancellationToken);

    private static Dictionary<string, ObservedState> FilterObserved(
        Dictionary<string, ObservedState> observed,
        string scope)
        => observed
            .Where(x => scope == ReleaseScopes.Certificates
                ? x.Value.Kind == SnapshotResourceKinds.Ssl
                : x.Value.Kind == SnapshotResourceKinds.Credential)
            .ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);

    private Task WriteAuditAsync(string action, GatewayRelease release, CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            release.CreatedBy,
            null,
            "gateway_release",
            release.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                deployment_id = release.DeploymentId,
                status = release.Status,
                version = release.Version,
                scope = release.Scope,
                failure = release.FailureSummary,
            }),
            null,
            cancellationToken);
}
