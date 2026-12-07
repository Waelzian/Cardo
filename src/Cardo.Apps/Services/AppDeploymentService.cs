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

/// <summary>应用部署读模型、创建、检查。生命周期操作与审批见 <see cref="AppDeploymentOperationsService"/>。</summary>
public sealed class AppDeploymentService(
    CardoDbContext db,
    AppDeploymentPlanner planner,
    AppPlacementService placement,
    AppDeploymentDispatcher dispatcher,
    INodeAgentGateway agentGateway,
    AuditEventWriter audit,
    IClock clock,
    IOptions<AppStoreOptions> options,
    ILogger<AppDeploymentService> logger)
{
    public async Task<AppDeploymentListResponse> ListAsync(
        Guid? nodeId,
        string? status,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(status)
            && !AppDeploymentStatuses.IsValid(status)
            && !string.Equals(status, "active", StringComparison.Ordinal))
        {
            throw BusinessErrorException.Invalid("invalid_filter", "部署状态筛选不合法。");
        }

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.AppDeployments.AsNoTracking().Where(x => x.DeletedAt == null);
        if (nodeId is not null)
        {
            query = query.Where(x => x.NodeId == nodeId);
        }

        if (string.Equals(status, "active", StringComparison.Ordinal))
        {
            query = query.Where(x => x.Status != AppDeploymentStatuses.Removed);
        }
        else if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(x => x.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x =>
                EF.Functions.ILike(x.Name, $"%{term}%")
                || db.AppPackages.Any(p => p.Id == x.PackageId && EF.Functions.ILike(p.Name, $"%{term}%")));
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = new List<AppDeploymentSummary>(rows.Count);
        foreach (var row in rows)
        {
            items.Add(await BuildSummaryAsync(row, cancellationToken));
        }

        return new AppDeploymentListResponse(items, total);
    }

    public async Task<AppDeploymentDetail> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var deployment = await db.AppDeployments
                             .AsNoTracking()
                             .FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, cancellationToken)
                         ?? throw BusinessErrorException.NotFound("应用部署");

        var package = await db.AppPackages
                          .AsNoTracking()
                          .FirstAsync(x => x.Id == deployment.PackageId, cancellationToken);
        var node = await db.Servers
                       .AsNoTracking()
                       .FirstAsync(x => x.Id == deployment.NodeId, cancellationToken);

        var revisions = await db.AppDeploymentRevisions
            .AsNoTracking()
            .Where(x => x.DeploymentId == id)
            .OrderByDescending(x => x.Number)
            .ToListAsync(cancellationToken);
        var versionIds = revisions.Select(x => x.PackageVersionId).Distinct().ToList();
        var versions = await db.AppPackageVersions
            .AsNoTracking()
            .Where(x => versionIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Version, cancellationToken);

        var operations = await db.AppDeploymentOperations
            .AsNoTracking()
            .Where(x => x.DeploymentId == id)
            .OrderByDescending(x => x.CreatedAt)
            .Take(20)
            .ToListAsync(cancellationToken);
        var operationIds = operations.Select(x => x.Id).ToList();
        var steps = await db.AppDeploymentSteps
            .AsNoTracking()
            .Where(x => operationIds.Contains(x.OperationId))
            .OrderBy(x => x.Sequence)
            .ToListAsync(cancellationToken);

        var target = revisions.FirstOrDefault(x => x.Id == deployment.TargetRevisionId)
                     ?? revisions.FirstOrDefault();
        var ports = await db.AppDeploymentPorts
            .AsNoTracking()
            .Where(x => x.DeploymentId == id)
            .OrderBy(x => x.HostPort)
            .ToListAsync(cancellationToken);

        var summary = AppDeploymentMapper.ToSummary(
            deployment,
            package,
            node,
            target is null ? null : versions.GetValueOrDefault(target.PackageVersionId),
            target?.Number,
            revisions.FirstOrDefault(x => x.Id == deployment.AppliedRevisionId)?.Number,
            ports);

        var config = target is null
            ? new Dictionary<string, string>()
            : AppDeploymentPlanner.DeserializeMap(target.ConfigJson);
        IReadOnlyList<string> secretKeys = [];
        if (target is { SecretsCiphertext.Length: > 0 })
        {
            try
            {
                secretKeys = planner.UnprotectSecrets(target.SecretsCiphertext).Keys.ToList();
            }
            catch (InvalidOperationException)
            {
                secretKeys = ["<无法解密>"];
            }
        }

        return new AppDeploymentDetail(
            summary,
            target?.PackageVersionId ?? Guid.Empty,
            config,
            secretKeys,
            revisions.Select(x => AppDeploymentMapper.ToRevision(
                    x,
                    versions.GetValueOrDefault(x.PackageVersionId) ?? "-"))
                .ToList(),
            operations.Select(x => AppDeploymentMapper.ToOperation(
                    x,
                    steps.Where(s => s.OperationId == x.Id).ToList()))
                .ToList(),
            AppDeploymentMapper.ParseCheck(deployment.LastCheckJson));
    }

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

        if (await db.AppDeployments.AnyAsync(x => x.DeletedAt == null && x.Name == name, cancellationToken))
        {
            throw BusinessErrorException.Conflict("deployment_name_exists", $"部署名称 {name} 已存在。");
        }

        var (version, package, manifest) = await LoadVersionAsync(
            request.PackageVersionId, cancellationToken);

        var tags = (request.Tags ?? []).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToList();
        var node = await placement.ResolveAsync(
            request.PlacementMode,
            request.NodeId,
            tags,
            manifest.Spec.Runtime,
            cancellationToken);
        EnsureConstraints(manifest, node);

        var deployment = new AppDeployment
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            PackageId = package.Id,
            NodeId = node.Id,
            PlacementMode = request.PlacementMode,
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
            clock.UtcNow);

        await planner.EnsureDependenciesAsync(manifest, node.Id, package.Id, cancellationToken);
        await planner.EnsurePortsAvailableAsync(node.Id, prepared.Ports, null, cancellationToken);

        deployment.TargetRevisionId = prepared.Revision.Id;
        var isSystem = package.System;
        deployment.Status = isSystem
            ? AppDeploymentStatuses.PendingApproval
            : AppDeploymentStatuses.Deploying;

        var operation = new AppDeploymentOperation
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deployment.Id,
            RevisionId = prepared.Revision.Id,
            Action = AppOperationActions.Install,
            Status = isSystem ? AppOperationStatuses.PendingApproval : AppOperationStatuses.Queued,
            RequestedByUserId = actor.Id,
            RequestedByName = actor.Name,
            ExpiresAt = isSystem ? clock.UtcNow.AddHours(options.Value.ApprovalExpiryHours) : null,
            CreatedAt = clock.UtcNow,
        };

        db.AppDeployments.Add(deployment);
        db.AppDeploymentRevisions.Add(prepared.Revision);
        db.AppDeploymentPorts.AddRange(prepared.Ports);
        db.AppDeploymentOperations.Add(operation);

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

        if (operation.Status == AppOperationStatuses.Queued)
        {
            await TryDispatchAsync(deployment.NodeId, cancellationToken);
        }

        return await GetAsync(deployment.Id, cancellationToken);
    }

    public async Task<AppCheckResponse> CheckAsync(
        Guid id,
        AppActor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await db.AppDeployments
                             .FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, cancellationToken)
                         ?? throw BusinessErrorException.NotFound("应用部署");

        var revision = deployment.TargetRevisionId is null
            ? null
            : await db.AppDeploymentRevisions
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == deployment.TargetRevisionId, cancellationToken);

        var now = clock.UtcNow;
        AppCheckResponse response;

        if (revision is null)
        {
            response = new AppCheckResponse(now, false, "部署没有目标修订。", null, [], []);
        }
        else
        {
            var requestId = Guid.NewGuid().ToString("N");
            try
            {
                var message = await agentGateway.RequestAppInspectionAsync(
                    deployment.NodeId,
                    requestId,
                    new Cardo.Agent.V1.ServerMessage
                    {
                        InspectAppDeployment = new Cardo.Agent.V1.InspectAppDeployment
                        {
                            DeploymentId = deployment.Id.ToString(),
                            RequestId = requestId,
                        },
                    },
                    cancellationToken);

                if (message.PayloadCase == Cardo.Agent.V1.AgentMessage.PayloadOneofCase.AppInspectionResult)
                {
                    response = Compare(revision, message.AppInspectionResult, now);
                }
                else
                {
                    response = new AppCheckResponse(
                        now,
                        false,
                        "代理没有返回检查结果。",
                        message.AgentError?.Message ?? "unknown_response",
                        [],
                        []);
                }
            }
            catch (Exception ex) when (ex is BusinessErrorException or OperationCanceledException)
            {
                response = new AppCheckResponse(
                    now,
                    false,
                    "无法连接节点代理。",
                    ex.Message,
                    [],
                    []);
            }
        }

        deployment.LastCheckedAt = now;
        deployment.LastCheckJson = AppDeploymentMapper.SerializeCheck(response);
        deployment.Health = response.Ok
            ? AppDeploymentHealths.Healthy
            : response.Containers.Count == 0
                ? AppDeploymentHealths.Offline
                : AppDeploymentHealths.Degraded;
        deployment.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "app.deployment.checked",
            actor.Id,
            actor.Name,
            "app_deployment",
            id.ToString(),
            JsonSerializer.Serialize(new { ok = response.Ok, diffs = response.Diffs.Count }),
            actor.IpAddress,
            cancellationToken);

        return response;
    }

    public static void EnsureConstraints(AppPackageManifest manifest, AppNodePlacement node)
    {
        if (!string.Equals(manifest.Spec.Constraints.Os, node.Os, StringComparison.OrdinalIgnoreCase))
        {
            throw BusinessErrorException.ConflictWithDetails(
                "node_unsupported",
                $"节点操作系统 {node.Os ?? "未知"} 与应用要求的 {manifest.Spec.Constraints.Os} 不一致。",
                new Dictionary<string, object?>
                {
                    ["os"] = node.Os,
                    ["required"] = manifest.Spec.Constraints.Os,
                });
        }

        if (string.IsNullOrWhiteSpace(node.Arch)
            || !manifest.Spec.Constraints.Arch.Contains(node.Arch, StringComparer.OrdinalIgnoreCase))
        {
            throw BusinessErrorException.ConflictWithDetails(
                "node_unsupported",
                $"节点架构 {node.Arch ?? "未知"} 不在应用支持范围。",
                new Dictionary<string, object?>
                {
                    ["arch"] = node.Arch,
                    ["supported"] = manifest.Spec.Constraints.Arch,
                });
        }

        var nodeTags = AppPlacementService.ReadStringArray(node.Tags);
        var missing = manifest.Spec.Constraints.Tags
            .Where(x => !nodeTags.Contains(x, StringComparer.Ordinal))
            .ToList();
        if (missing.Count > 0)
        {
            throw BusinessErrorException.ConflictWithDetails(
                "node_not_eligible",
                $"节点缺少应用要求的标签：{string.Join('、', missing)}。",
                new Dictionary<string, object?> { ["missingTags"] = missing });
        }
    }

    private async Task<(AppPackageVersion Version, AppPackage Package, AppPackageManifest Manifest)>
        LoadVersionAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var version = await db.AppPackageVersions
                          .AsNoTracking()
                          .FirstOrDefaultAsync(x => x.Id == versionId, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("应用包版本");

        var package = await db.AppPackages
                          .AsNoTracking()
                          .FirstOrDefaultAsync(
                              x => x.Id == version.PackageId && x.DeletedAt == null,
                              cancellationToken)
                      ?? throw BusinessErrorException.NotFound("应用包");

        return (version, package, AppPackageManifestParser.Parse(version.ManifestJson));
    }

    private async Task<AppDeploymentSummary> BuildSummaryAsync(
        AppDeployment deployment,
        CancellationToken cancellationToken)
    {
        var package = await db.AppPackages
            .AsNoTracking()
            .FirstAsync(x => x.Id == deployment.PackageId, cancellationToken);
        var node = await db.Servers
            .AsNoTracking()
            .FirstAsync(x => x.Id == deployment.NodeId, cancellationToken);

        var revisionIds = new[] { deployment.TargetRevisionId, deployment.AppliedRevisionId }
            .Where(x => x is not null)
            .Select(x => x!.Value)
            .Distinct()
            .ToList();
        var revisions = await db.AppDeploymentRevisions
            .AsNoTracking()
            .Where(x => revisionIds.Contains(x.Id))
            .ToListAsync(cancellationToken);

        var target = revisions.FirstOrDefault(x => x.Id == deployment.TargetRevisionId);
        var applied = revisions.FirstOrDefault(x => x.Id == deployment.AppliedRevisionId);
        var version = target is null
            ? null
            : await db.AppPackageVersions
                .AsNoTracking()
                .Where(x => x.Id == target.PackageVersionId)
                .Select(x => x.Version)
                .FirstOrDefaultAsync(cancellationToken);

        return AppDeploymentMapper.ToSummary(
            deployment,
            package,
            node,
            version,
            target?.Number,
            applied?.Number,
            []);
    }

    private AppCheckResponse Compare(
        AppDeploymentRevision revision,
        Cardo.Agent.V1.AppInspectionResult result,
        DateTimeOffset now)
    {
        var plan = JsonSerializer.Deserialize<AppPlan>(
                       revision.PlanTemplateJson, AppPackageManifestParser.JsonOptions)
                   ?? throw new InvalidOperationException("部署计划模板为空。");

        var actual = result.Containers.ToDictionary(x => x.Name, StringComparer.Ordinal);
        var diffs = new List<string>();

        foreach (var expected in plan.Containers)
        {
            if (!actual.TryGetValue(expected.Name, out var container))
            {
                diffs.Add($"缺少容器 {expected.Name}");
                continue;
            }

            if (!string.Equals(container.State, "running", StringComparison.Ordinal))
            {
                diffs.Add($"容器 {expected.Name} 状态为 {container.State}");
            }

            if (string.Equals(container.Health, "unhealthy", StringComparison.Ordinal))
            {
                diffs.Add($"容器 {expected.Name} 健康检查失败");
            }

            if (!SameImage(expected.Image, container.Image))
            {
                diffs.Add($"容器 {expected.Name} 镜像为 {container.Image}，期望 {expected.Image}");
            }
        }

        var containers = result.Containers
            .Select(x => new AppContainerState(
                x.Name,
                x.ContainerId,
                x.State,
                string.IsNullOrWhiteSpace(x.Health) ? null : x.Health,
                x.Image,
                x.StartedAtUnix > 0
                    ? DateTimeOffset.FromUnixTimeSeconds(x.StartedAtUnix)
                    : null))
            .ToList();

        var ok = result.Ok && diffs.Count == 0;
        return new AppCheckResponse(
            now,
            ok,
            ok ? "与目标修订一致。" : $"{diffs.Count} 项差异。",
            string.IsNullOrWhiteSpace(result.Error) ? null : result.Error,
            containers,
            diffs);
    }

    private static bool SameImage(string expected, string actual)
    {
        static string Normalize(string image)
        {
            var value = image.Trim();
            foreach (var prefix in new[] { "docker.io/library/", "docker.io/", "library/" })
            {
                if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return value[prefix.Length..];
                }
            }

            return value;
        }

        return string.Equals(Normalize(expected), Normalize(actual), StringComparison.OrdinalIgnoreCase);
    }

    private async Task TryDispatchAsync(Guid nodeId, CancellationToken cancellationToken)
    {
        try
        {
            await dispatcher.DispatchQueuedAsync(nodeId, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "立即下发应用部署到节点 {NodeId} 失败，等待后台补发。", nodeId);
        }
    }
}

/// <summary>节点删除保护：仍有未结束的应用部署时拒绝删除。</summary>
public sealed class AppNodeDeletionGuard(CardoDbContext db) : INodeDeletionGuard
{
    public async Task EnsureCanDeleteAsync(Guid serverId, CancellationToken cancellationToken)
    {
        var active = await db.AppDeployments
            .AsNoTracking()
            .AnyAsync(
                x => x.NodeId == serverId
                     && x.DeletedAt == null
                     && x.Status != AppDeploymentStatuses.Removed,
                cancellationToken);

        if (active)
        {
            throw BusinessErrorException.Conflict(
                "node_has_deployments",
                "节点仍有应用部署；请先删除或迁移这些部署。");
        }
    }
}
