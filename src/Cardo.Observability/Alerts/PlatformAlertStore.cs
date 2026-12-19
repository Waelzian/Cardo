using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Observability.Contracts;
using Cardo.Shared;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Observability.Alerts;

/// <summary>平台与 vmalert 告警查询；支持按来源与环境范围过滤。</summary>
public sealed class PlatformAlertStore(CardoDbContext db, IEnvironmentContext envContext)
{
    public async Task<PlatformAlertPage> ListAsync(
        string? state,
        string? kind,
        string? severity,
        string? sourceFilter,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var source = db.PlatformAlertEvents.AsNoTracking();

        var srcNorm = (sourceFilter ?? "all").Trim().ToLowerInvariant();
        if (srcNorm == "vmalert")
        {
            source = source.Where(x => x.Kind.StartsWith("vmalert:"));
        }
        else if (srcNorm == "platform")
        {
            source = source.Where(x => !x.Kind.StartsWith("vmalert:"));
        }

        if (envContext.IsResolved && !envContext.IsPlatformAdmin)
        {
            var envId = envContext.EnvironmentId;
            var visibleGw = await db.GatewayEnvironmentGrants
                .AsNoTracking()
                .Where(g => g.EnvironmentId == envId)
                .Select(g => g.DeploymentId.ToString())
                .ToListAsync(cancellationToken);
            var visibleCerts = await db.Certificates
                .AsNoTracking()
                .Where(c => c.EnvironmentId == envId)
                .Select(c => c.Id.ToString())
                .ToListAsync(cancellationToken);
            source = source.Where(x =>
                (x.SubjectType != "gateway" || visibleGw.Contains(x.SubjectId))
                && (x.SubjectType != "certificate" || visibleCerts.Contains(x.SubjectId)));
        }

        if (!string.IsNullOrWhiteSpace(state))
        {
            var value = state.Trim();
            source = source.Where(x => x.State == value);
        }

        if (!string.IsNullOrWhiteSpace(kind))
        {
            var value = kind.Trim();
            source = source.Where(x => x.Kind == value);
        }

        if (!string.IsNullOrWhiteSpace(severity))
        {
            var value = severity.Trim();
            source = source.Where(x => x.Severity == value);
        }

        var total = await source.CountAsync(cancellationToken);
        page = page < 1 ? 1 : page;
        pageSize = pageSize switch
        {
            < 1 => 25,
            > 100 => 100,
            _ => pageSize,
        };

        var rows = await source
            .OrderByDescending(x => x.State == PlatformAlertStates.Firing)
            .ThenByDescending(x => x.StartedAt)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var open = await source
            .Where(x => x.State == PlatformAlertStates.Firing)
            .GroupBy(x => x.Severity)
            .Select(x => new { Severity = x.Key, Count = x.Count() })
            .ToListAsync(cancellationToken);

        return new PlatformAlertPage(
            rows.Select(ToResponse).ToList(),
            total,
            open.FirstOrDefault(x => x.Severity == PlatformAlertSeverities.Critical)?.Count ?? 0,
            open.FirstOrDefault(x => x.Severity == PlatformAlertSeverities.Warning)?.Count ?? 0);
    }

    public async Task<IReadOnlyList<PlatformAlertEvent>> ListOpenAsync(
        int take,
        CancellationToken cancellationToken)
        => await db.PlatformAlertEvents
            .AsNoTracking()
            .Where(x => x.State == PlatformAlertStates.Firing)
            .OrderByDescending(x => x.Severity == PlatformAlertSeverities.Critical)
            .ThenByDescending(x => x.StartedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public static PlatformAlertResponse ToResponse(PlatformAlertEvent alert)
        => new(
            alert.Id,
            alert.Kind,
            alert.SubjectType,
            alert.SubjectId,
            alert.SubjectName,
            alert.Severity,
            alert.State,
            alert.Summary,
            ParseDetail(alert.Detail),
            alert.StartedAt,
            alert.LastSeenAt,
            alert.ResolvedAt,
            alert.NotifiedAt);

    private static JsonElement? ParseDetail(string detail)
    {
        try
        {
            using var document = JsonDocument.Parse(detail);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
