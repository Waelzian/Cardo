using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Observability.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Observability.Alerts;

/// <summary>平台告警只读查询；事件由 PlatformAlertEvaluator 独占写入。</summary>
public sealed class PlatformAlertStore(CardoDbContext db)
{
    public async Task<PlatformAlertPage> ListAsync(
        string? state,
        string? kind,
        string? severity,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var source = db.PlatformAlertEvents.AsNoTracking();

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

        var open = await db.PlatformAlertEvents
            .AsNoTracking()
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
