using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 发布编排：创建 queued 发布并冻结快照，由后台执行器异步 apply。
/// 本地校验失败不创建发布；远程预检失败保留快照并置 blocked。
/// </summary>
public sealed class ReleaseService(
    CardoDbContext db,
    DeploymentService deployments,
    GatewayCompilationService compilation,
    ChangesetService changesets,
    ApisixPrecheckService precheck,
    Security.GatewaySecretProtector protector,
    AuditEventWriter audit,
    IClock clock)
{
    private static readonly JsonSerializerOptions JsonWeb = new(JsonSerializerDefaults.Web);

    public async Task<PagedResponse<ReleaseSummary>> ListAsync(
        Guid deploymentId,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var source = db.GatewayReleases.Where(x => x.DeploymentId == deploymentId);
        var total = await source.CountAsync(cancellationToken);
        var releases = await source
            .OrderByDescending(x => x.CreatedAt)
            .Skip((query.NormalizedPage - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        return new PagedResponse<ReleaseSummary>(
            releases.Select(ToSummary).ToList(),
            total);
    }

    public async Task<ReleaseDetail> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var release = await db.GatewayReleases
                          .Include(x => x.Steps)
                          .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("发布");

        return new ReleaseDetail(
            ToSummary(release),
            ParseObject(release.Diff),
            ParseObject(release.Validation),
            release.Steps
                .OrderBy(x => x.Sequence)
                .Select(ToStep)
                .ToList());
    }

    public async Task<PrecheckResponse> PrecheckAsync(Guid deploymentId, CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        var compiled = await compilation.CompileAsync(deploymentId, cancellationToken);
        var issues = compiled.Blocking
            .Select(x => new CompileIssueResponse(x.Code, x.Message, x.Kind, x.ResourceId, x.ResourceName))
            .ToList();

        if (issues.Count > 0)
        {
            return new PrecheckResponse(
                false,
                issues,
                compiled.Warnings,
                deployment.ApisixVersion,
                0,
                false,
                false,
                clock.UtcNow);
        }

        var remote = await precheck.CheckAsync(deployment, compiled.AllResources, cancellationToken);
        issues.AddRange(remote.Issues
            .Select(x => new CompileIssueResponse(x.Code, x.Message, x.Kind, x.ResourceId, x.ResourceName)));

        return new PrecheckResponse(
            issues.Count == 0,
            issues,
            [.. compiled.Warnings, .. remote.Warnings],
            remote.Version,
            remote.PluginCount,
            remote.AdminKeyValid,
            remote.ViewerKeyValid,
            clock.UtcNow);
    }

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
        var snapshot = new ConfigSnapshot
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            Version = version,
            Source = SnapshotSources.Publish,
            Hash = compiled.Hash,
            Baseline = compiled.Baseline,
            RoutePolicies = SerializePolicies(compiled.Policies),
            ResourceCount = compiled.AllResources.Count,
            CreatedAt = now,
            CreatedBy = actor.Id,
        };

        foreach (var resource in compiled.AllResources)
        {
            snapshot.Resources.Add(new SnapshotResource
            {
                SnapshotId = snapshot.Id,
                Kind = resource.Kind,
                ResourceId = resource.ResourceId,
                Body = ResourceNormalizer.Serialize(resource.Body),
                Hash = resource.Hash,
                Dependencies = JsonSerializer.Serialize(resource.Dependencies),
            });

            foreach (var secret in resource.Secrets)
            {
                db.SnapshotSecrets.Add(new SnapshotSecret
                {
                    Id = Guid.CreateVersion7(),
                    SnapshotId = snapshot.Id,
                    Kind = secret.Kind,
                    ResourceId = secret.ResourceId,
                    FieldPath = secret.FieldPath,
                    Ciphertext = protector.ProtectPluginSecret(secret.Value),
                });
            }
        }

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

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            [CardoAdvisoryLocks.ForDeployment(deploymentId)],
            cancellationToken);

        await EnsureNoActiveReleaseAsync(deploymentId, cancellationToken);

        var current = deployment.AppliedReleaseId is { } appliedId
            ? await db.GatewayReleases
                .Where(x => x.Id == appliedId)
                .Select(x => x.Version)
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        var now = clock.UtcNow;
        var release = new GatewayRelease
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            SnapshotId = target.SnapshotId,
            Version = target.Version,
            Status = ReleaseStatuses.Queued,
            Source = SnapshotSources.Rollback,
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

    private async Task EnsureNoActiveReleaseAsync(Guid deploymentId, CancellationToken cancellationToken)
    {
        var active = await db.GatewayReleases.AnyAsync(
            x => x.DeploymentId == deploymentId
                 && (x.Status == ReleaseStatuses.Queued || x.Status == ReleaseStatuses.Applying),
            cancellationToken);

        if (active)
        {
            throw BusinessErrorException.Conflict(
                "release_in_progress",
                "该部署已有进行中的发布。");
        }
    }

    private async Task EnsureHasChangesAsync(
        Guid deploymentId,
        CompiledGateway compiled,
        CancellationToken cancellationToken)
    {
        // 编译 hash 含密钥指纹；密钥轮换而 body 仍是通用占位符时也能识别为变更。
        var targetHash = await (
                from deployment in db.GatewayDeployments
                join release in db.GatewayReleases on deployment.TargetReleaseId equals release.Id
                join snapshot in db.ConfigSnapshots on release.SnapshotId equals snapshot.Id
                where deployment.Id == deploymentId
                select snapshot.Hash)
            .FirstOrDefaultAsync(cancellationToken);

        if (targetHash is not null
            && !string.Equals(targetHash, compiled.Hash, StringComparison.Ordinal))
        {
            return;
        }

        var observed = await db.ObservedResources
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var desired = compiled.AllResources;
        var matches = observed.Count == desired.Count;

        if (matches)
        {
            foreach (var resource in desired)
            {
                var current = observed.FirstOrDefault(
                    x => x.Kind == resource.Kind && x.ResourceId == resource.ResourceId);

                if (current is null || !MatchesObserved(resource.Body, current.Body))
                {
                    matches = false;
                    break;
                }
            }
        }

        if (matches)
        {
            throw BusinessErrorException.Conflict("no_changes", "当前草稿与运行时受管配置完全一致。");
        }
    }

    private static bool MatchesObserved(JsonNode expected, string observedBody)
    {
        try
        {
            return JsonNode.Parse(observedBody) is { } observed
                   && ApisixVerification.MatchesManaged(expected, observed);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string SerializePolicies(IReadOnlyList<CompiledRoutePolicy> policies)
        => JsonSerializer.Serialize(policies.Select(x => new
        {
            routeId = x.RouteId,
            protection = x.Protection,
            resourceIdentifier = x.ResourceIdentifier,
            methodScopes = x.MethodScopes,
        }));

    private static ReleaseSummary ToSummary(GatewayRelease release)
        => new(
            release.Id,
            release.DeploymentId,
            release.SnapshotId,
            release.Version,
            release.Status,
            release.Source,
            release.Scope,
            release.TargetReleaseId,
            release.PreviousReleaseId,
            release.ChangeCount,
            release.Note,
            release.FailureSummary,
            release.ExecutorId,
            release.CreatedAt,
            release.CreatedBy,
            release.StartedAt,
            release.CompletedAt);

    private static ReleaseStepResponse ToStep(ReleaseStep step)
        => new(
            step.Id,
            step.Sequence,
            step.Phase,
            step.Action,
            step.Kind,
            step.ResourceId,
            step.Before,
            step.After,
            step.HttpStatus,
            step.Error,
            step.CompensationStatus,
            step.StartedAt,
            step.CompletedAt);

    private static JsonObject ParseObject(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
