using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// credential_sync 系统发布：以当前目标快照为基线，移除已撤销/过期/已删除的凭据，
/// 生成仅凭据范围的发布。不读取草稿、不切换 route_policies、不进入变更集差异。
/// </summary>
public sealed class CredentialSyncReleaseService(
    CardoDbContext db,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<Guid?> TryCreateAsync(Guid deploymentId, CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
            .FirstOrDefaultAsync(x => x.Id == deploymentId && x.DeletedAt == null, cancellationToken);

        if (deployment?.AppliedReleaseId is not { } appliedReleaseId)
        {
            return null;
        }

        // 存在未收敛发布时不基于旧快照造系统发布；下一轮扫描在收敛后重试。
        if (deployment.TargetReleaseId != deployment.AppliedReleaseId)
        {
            return null;
        }

        if (await db.GatewayReleases.AnyAsync(
                x => x.DeploymentId == deploymentId
                     && (x.Status == ReleaseStatuses.Queued || x.Status == ReleaseStatuses.Applying),
                cancellationToken))
        {
            return null;
        }

        var target = await db.GatewayReleases
            .FirstOrDefaultAsync(x => x.Id == appliedReleaseId, cancellationToken);

        if (target?.SnapshotId is not { } snapshotId)
        {
            return null;
        }

        var snapshot = await db.ConfigSnapshots
            .Include(x => x.Resources)
            .FirstOrDefaultAsync(x => x.Id == snapshotId, cancellationToken);

        if (snapshot is null)
        {
            return null;
        }

        var consumers = await db.GatewayConsumers
            .Where(x => x.DeploymentId == deploymentId)
            .Select(x => new
            {
                x.Id,
                x.Username,
                x.Enabled,
                x.ConsumerGroupId,
            })
            .ToDictionaryAsync(x => x.Id, x => x, cancellationToken);

        var disabledGroups = await db.GatewayConsumerGroups
            .Where(x => x.DeploymentId == deploymentId && !x.Enabled)
            .Select(x => x.Id)
            .ToHashSetAsync(cancellationToken);

        var credentials = await db.GatewayConsumerCredentials
            .Where(x => consumers.Keys.Contains(x.ConsumerId))
            .ToListAsync(cancellationToken);

        var now = clock.UtcNow;
        var removed = new List<SnapshotResource>();
        var removedReasons = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var resource in snapshot.Resources
                     .Where(x => x.Kind == SnapshotResourceKinds.Credential))
        {
            var parts = resource.ResourceId.Split('/', 2);

            if (parts.Length != 2 || !Guid.TryParse(parts[1], out var credentialId))
            {
                continue;
            }

            var credential = credentials.FirstOrDefault(x => x.Id == credentialId);
            var consumer = credential is null ? null : consumers.GetValueOrDefault(credential.ConsumerId);
            var consumerUnavailable = consumer is null
                                      || !consumer.Enabled
                                      || consumer.ConsumerGroupId is { } groupId
                                      && disabledGroups.Contains(groupId);

            var reason = consumerUnavailable
                ? "consumer_disabled_or_deleted"
                : credential is null
                    || credential.RevokedAt is not null
                    || (credential.ExpiresAt is not null && credential.ExpiresAt <= now)
                        ? "credential_revoked_or_expired"
                        : null;

            if (reason is not null)
            {
                removed.Add(resource);
                removedReasons[resource.ResourceId] = reason;
            }
        }

        if (removed.Count == 0)
        {
            return null;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            [CardoAdvisoryLocks.ForDeployment(deploymentId)],
            cancellationToken);

        if (await db.GatewayReleases.AnyAsync(
                x => x.DeploymentId == deploymentId
                     && (x.Status == ReleaseStatuses.Queued || x.Status == ReleaseStatuses.Applying),
                cancellationToken))
        {
            return null;
        }

        var version = (await db.ConfigSnapshots
            .Where(x => x.DeploymentId == deploymentId)
            .MaxAsync(x => (long?)x.Version, cancellationToken) ?? 0) + 1;

        var kept = snapshot.Resources
            .Where(x => !removed.Exists(r => r.Kind == x.Kind && r.ResourceId == x.ResourceId))
            .ToList();

        // 快照内容已裁剪，不能沿用旧 hash；按保留资源重算，供漂移与变更集比较。
        var snapshotHash = ResourceNormalizer.HashResourceSet(
            kept.Select(x => (x.Kind, x.ResourceId, x.Hash)));

        var newSnapshot = new ConfigSnapshot
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            Version = version,
            Source = SnapshotSources.CredentialSync,
            Hash = snapshotHash,
            Baseline = snapshot.Baseline,
            RoutePolicies = snapshot.RoutePolicies,
            ResourceCount = kept.Count,
            CreatedAt = now,
            CreatedBy = null,
        };

        foreach (var resource in kept)
        {
            newSnapshot.Resources.Add(new SnapshotResource
            {
                SnapshotId = newSnapshot.Id,
                Kind = resource.Kind,
                ResourceId = resource.ResourceId,
                Body = resource.Body,
                Hash = resource.Hash,
                Dependencies = resource.Dependencies,
            });
        }

        var secrets = await db.SnapshotSecrets
            .Where(x => x.SnapshotId == snapshot.Id)
            .ToListAsync(cancellationToken);

        foreach (var secret in secrets.Where(x => removed.All(r =>
                     r.Kind != x.Kind || r.ResourceId != x.ResourceId)))
        {
            db.SnapshotSecrets.Add(new SnapshotSecret
            {
                Id = Guid.CreateVersion7(),
                SnapshotId = newSnapshot.Id,
                Kind = secret.Kind,
                ResourceId = secret.ResourceId,
                FieldPath = secret.FieldPath,
                Ciphertext = secret.Ciphertext,
            });
        }

        db.ConfigSnapshots.Add(newSnapshot);

        var release = new GatewayRelease
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            SnapshotId = newSnapshot.Id,
            Version = version,
            Status = ReleaseStatuses.Queued,
            Source = SnapshotSources.CredentialSync,
            Scope = ReleaseScopes.Credentials,
            PreviousReleaseId = deployment.AppliedReleaseId,
            ChangeCount = removed.Count,
            Diff = JsonSerializer.Serialize(new
            {
                items = removed.Select(x => new
                {
                    kind = x.Kind,
                    id = x.ResourceId,
                    action = "removed",
                    reason = removedReasons.GetValueOrDefault(x.ResourceId, "credential_unavailable"),
                }),
            }),
            Validation = JsonSerializer.Serialize(new
            {
                blocking = Array.Empty<object>(),
                warnings = Array.Empty<string>(),
            }),
            Note = "系统同步：移除已撤销、过期或所属调用方已停用的 API Key。",
            CreatedAt = now,
            CreatedBy = null,
            CreatedByName = "system",
        };

        db.GatewayReleases.Add(release);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.credential.sync_requested",
            null,
            "credential-sync",
            "gateway_release",
            release.Id.ToString(),
            JsonSerializer.Serialize(new { deployment_id = deploymentId, removed = removed.Count }),
            null,
            cancellationToken);

        return release.Id;
    }
}
