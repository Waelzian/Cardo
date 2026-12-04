using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

/// <summary>注册表读模型：跨环境列表、单台详情与摘要计数。</summary>
public sealed class GatewayRegistryQueryService(
    CardoDbContext db,
    IOptions<GatewayAgentOptions> agentOptions,
    IClock clock)
{
    public async Task<PagedResponse<GatewayRegistryEntry>> ListAsync(
        Guid? environmentId,
        string? kind,
        string? health,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        var kindFilter = NormalizeKindFilter(kind);
        var healthFilter = NormalizeHealthFilter(health);
        var page = query.NormalizedPage;
        var pageSize = query.NormalizedPageSize;
        var search = query.NormalizedSearch;

        var source = db.GatewayDeployments
            .Include(x => x.Environment)
            .Where(x => x.DeletedAt == null);

        if (environmentId is { } envId)
        {
            source = source.Where(x => x.EnvironmentId == envId);
        }

        if (kindFilter is not null)
        {
            source = source.Where(x => x.Kind == kindFilter);
        }

        if (healthFilter is not null)
        {
            source = source.Where(x => x.LastHealthStatus == healthFilter);
        }

        if (search is not null)
        {
            source = source.Where(x => EF.Functions.ILike(x.Name, $"%{search}%")
                                       || EF.Functions.ILike(x.AdminUrl, $"%{search}%")
                                       || EF.Functions.ILike(x.Environment!.Name, $"%{search}%"));
        }

        var total = await source.CountAsync(cancellationToken);
        var rows = await source
            .OrderBy(x => x.Environment!.SortOrder)
            .ThenBy(x => x.SortOrder)
            .ThenBy(x => x.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResponse<GatewayRegistryEntry>(
            await MapAsync(rows, cancellationToken),
            total);
    }

    public async Task<GatewayRegistrySummary> SummaryAsync(CancellationToken cancellationToken)
    {
        var rows = await db.GatewayDeployments
            .Where(x => x.DeletedAt == null)
            .GroupBy(x => new { x.Kind, x.LastHealthStatus })
            .Select(g => new { g.Key.Kind, g.Key.LastHealthStatus, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var total = rows.Sum(x => x.Count);
        var managed = rows.Where(x => x.Kind == GatewayKinds.Managed).Sum(x => x.Count);
        var healthy = rows.Where(x => x.LastHealthStatus == DeploymentHealthStatuses.Healthy).Sum(x => x.Count);

        return new GatewayRegistrySummary(
            total,
            managed,
            total - managed,
            healthy,
            total - healthy);
    }

    public async Task<GatewayRegistryEntry> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.GatewayDeployments
                      .Include(x => x.Environment)
                      .FirstOrDefaultAsync(x => x.Id == id && x.DeletedAt == null, cancellationToken)
                  ?? throw BusinessErrorException.NotFound("网关实例");

        var mapped = await MapAsync([row], cancellationToken);
        return mapped[0];
    }

    private async Task<List<GatewayRegistryEntry>> MapAsync(
        IReadOnlyList<GatewayDeployment> rows,
        CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var ids = rows.Select(x => x.Id).ToList();

        var capabilities = await db.DeploymentCapabilities
            .AsNoTracking()
            .Where(x => ids.Contains(x.DeploymentId))
            .Select(x => new { x.DeploymentId, x.CardoAuthPresent })
            .ToDictionaryAsync(x => x.DeploymentId, x => x.CardoAuthPresent, cancellationToken);

        var drifting = (await db.DriftReports
                .AsNoTracking()
                .Where(x => ids.Contains(x.DeploymentId) && x.Status == DriftReportStatuses.Open)
                .Select(x => x.DeploymentId)
                .Distinct()
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var agentRows = await db.GatewayAgents
            .AsNoTracking()
            .Where(x => ids.Contains(x.DeploymentId) && x.Status == GatewayAgentStatuses.Active)
            .Select(x => new { x.DeploymentId, x.LastSeenAt })
            .ToListAsync(cancellationToken);

        var offlineAfter = clock.UtcNow.AddSeconds(-agentOptions.Value.OfflineAfterSeconds);

        var agentsByDeployment = agentRows
            .GroupBy(x => x.DeploymentId)
            .ToDictionary(
                x => x.Key,
                x => new
                {
                    Count = x.Count(),
                    Online = x.Count(agent => agent.LastSeenAt is { } seen && seen >= offlineAfter),
                });

        return rows.Select(row =>
        {
            var agents = agentsByDeployment.GetValueOrDefault(row.Id);

            return new GatewayRegistryEntry(
                row.Id,
                row.Name,
                row.EnvironmentId,
                row.Environment?.Name ?? string.Empty,
                row.Kind,
                row.AdminUrl,
                row.DataPlaneUrl,
                row.LastHealthStatus,
                row.LastHealthLatencyMs,
                row.LastHealthAt,
                row.ApisixVersion,
                row.CardoAuthVersion,
                capabilities.GetValueOrDefault(row.Id),
                row.IdentityMode,
                row.TargetReleaseId,
                row.AppliedReleaseId,
                drifting.Contains(row.Id),
                agents?.Count ?? 0,
                agents?.Online ?? 0,
                GatewayCapabilityPolicy.For(row),
                row.UpdatedAt,
                RowVersion.Read(db, row));
        }).ToList();
    }

    private static string? NormalizeKindFilter(string? kind)
    {
        if (string.IsNullOrWhiteSpace(kind))
        {
            return null;
        }

        var value = kind.Trim().ToLowerInvariant();

        if (!GatewayKinds.IsValid(value))
        {
            throw BusinessErrorException.Invalid(
                "invalid_filter",
                "kind 只能是 managed 或 external。");
        }

        return value;
    }

    private static string? NormalizeHealthFilter(string? health)
    {
        if (string.IsNullOrWhiteSpace(health))
        {
            return null;
        }

        var value = health.Trim().ToLowerInvariant();

        if (!DeploymentHealthStatuses.IsValid(value))
        {
            throw BusinessErrorException.Invalid(
                "invalid_filter",
                "health 取值不合法。");
        }

        return value;
    }
}
