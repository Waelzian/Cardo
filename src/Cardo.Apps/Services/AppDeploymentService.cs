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

namespace Cardo.Apps.Services;

/// <summary>应用部署读模型、创建、检查。生命周期操作与审批见 <see cref="AppDeploymentOperationsService"/>。</summary>
public sealed partial class AppDeploymentService(
    CardoDbContext db,
    AppDeploymentPlanner planner,
    AppPackageVersionVerifier verifier,
    AppPlacementService placement,
    NodeSandboxPolicy sandbox,
    AppDeploymentDispatcher dispatcher,
    INodeAgentGateway agentGateway,
    AuditEventWriter audit,
    IClock clock,
    IOptions<AppStoreOptions> options,
    IEnvironmentContext envContext,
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

        var query = db.AppDeployments
            .AsNoTracking()
            .Where(x => x.DeletedAt == null && x.EnvironmentId == envContext.EnvironmentId);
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
                             .FirstOrDefaultAsync(
                                 x => x.Id == id && x.DeletedAt == null && x.EnvironmentId == envContext.EnvironmentId,
                                 cancellationToken)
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

        var hostIps = target is null
            ? null
            : AppDeploymentPlanner.PortsFromRevision(target)
                .ToDictionary(x => (x.ContainerName, x.PortName), x => x.HostIp);
        var resources = target is null
            ? null
            : AppDeploymentPlanner.ResourcesFromRevision(target);

        var summary = AppDeploymentMapper.ToSummary(
            deployment,
            package,
            node,
            target is null ? null : versions.GetValueOrDefault(target.PackageVersionId),
            target?.Number,
            revisions.FirstOrDefault(x => x.Id == deployment.AppliedRevisionId)?.Number,
            ports,
            hostIps);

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
            AppDeploymentMapper.ParseCheck(deployment.LastCheckJson),
            resources);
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
}
