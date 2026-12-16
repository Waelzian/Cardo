using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Observability.Contracts;
using Cardo.Observability.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.SecurityAudit;

/// <summary>运维与配置审计：控制面 PostgreSQL，完整覆盖。</summary>
public sealed class OperationsAuditAdapter(
    CardoDbContext db,
    IOptions<SecurityAuditOptions> options)
{
    private readonly SecurityAuditOptions _options = options.Value;

    public async Task<SecurityAuditPage> QueryAsync(
        SecurityAuditQuery query,
        CancellationToken cancellationToken)
    {
        var source = db.AuditEvents.AsNoTracking()
            .Where(x => x.OccurredAt >= query.From && x.OccurredAt < query.To);

        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            var action = query.Action.Trim();
            source = source.Where(x => x.Action.StartsWith(action));
        }

        if (query.ActorId is { } actorId)
        {
            source = source.Where(x => x.ActorId == actorId);
        }

        if (!string.IsNullOrWhiteSpace(query.Result))
        {
            var result = query.Result.Trim();
            source = source.Where(x => x.Result == result);
        }

        if (!string.IsNullOrWhiteSpace(query.RequestId))
        {
            var requestId = query.RequestId.Trim();
            source = source.Where(x => x.RequestId == requestId);
        }

        if (query.Category is { } category)
        {
            var prefixes = CategoryPrefixes(category);
            if (prefixes.Count > 0)
            {
                source = source.Where(x => prefixes.Any(prefix => x.Action.StartsWith(prefix)));
            }
        }

        if (!string.IsNullOrWhiteSpace(query.Cursor))
        {
            if (!AuditCursorCodec.TryDecode(query.Cursor, out var cursor)
                || cursor is null
                || !long.TryParse(cursor.Id, out var cursorId))
            {
                throw BusinessErrorException.Invalid("invalid_cursor", "审计查询游标不合法。");
            }

            source = source.Where(x =>
                x.OccurredAt < cursor.At
                || (x.OccurredAt == cursor.At && x.Id < cursorId));
        }

        var take = Math.Clamp(query.Limit, 1, _options.MaxLimit);
        var rows = await source
            .OrderByDescending(x => x.OccurredAt)
            .ThenByDescending(x => x.Id)
            .Take(take + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > take;
        var page = rows.Take(take).ToList();

        var items = page.Select(ToEvent).ToList();
        var nextCursor = hasMore && page.Count > 0
            ? AuditCursorCodec.Encode(page[^1].OccurredAt, page[^1].Id.ToString())
            : null;

        return new SecurityAuditPage(
            SecurityAuditSources.Operations,
            1,
            items,
            nextCursor,
            hasMore,
            SecurityAuditCoverage.Complete,
            _options.OperationsRetentionDays,
            []);
    }

    public async Task<SecurityAuditSourceStatus> ProbeAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.Database.ExecuteSqlRawAsync("SELECT 1", cancellationToken);
            return new SecurityAuditSourceStatus(
                SecurityAuditSources.Operations,
                true,
                SecurityAuditCoverage.Complete,
                _options.OperationsRetentionDays,
                null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new SecurityAuditSourceStatus(
                SecurityAuditSources.Operations,
                false,
                SecurityAuditCoverage.Complete,
                _options.OperationsRetentionDays,
                "probe_failed");
        }
    }

    private static SecurityAuditEvent ToEvent(Cardo.Data.Entities.AuditEvent row)
        => new(
            row.Id.ToString(),
            row.OccurredAt,
            SecurityAuditSources.Operations,
            CategoryOf(row.Action),
            new SecurityAuditActor(
                row.ActorType,
                row.ActorId?.ToString(),
                row.ActorName),
            row.Action,
            new SecurityAuditTarget(row.TargetType, row.TargetId),
            row.Result,
            row.RequestId,
            SecurityAuditCoverage.Complete,
            BuildDetails(row));

    private static JsonElement BuildDetails(Cardo.Data.Entities.AuditEvent row)
    {
        var details = new JsonObject
        {
            ["actor_type"] = row.ActorType,
        };

        if (!string.IsNullOrWhiteSpace(row.Detail))
        {
            try
            {
                details["detail"] = JsonNode.Parse(row.Detail);
            }
            catch (JsonException)
            {
                details["detail"] = row.Detail;
            }
        }

        if (!string.IsNullOrWhiteSpace(row.IpAddress))
        {
            details["ip_address"] = row.IpAddress;
        }

        if (!string.IsNullOrWhiteSpace(row.UserAgent))
        {
            details["user_agent"] = row.UserAgent;
        }

        return JsonSerializer.SerializeToElement(details);
    }

    private static string CategoryOf(string action)
    {
        if (action.StartsWith("panel.login", StringComparison.Ordinal)
            || action.StartsWith("panel.logout", StringComparison.Ordinal)
            || action.StartsWith("panel.session", StringComparison.Ordinal)
            || action.StartsWith("panel.break_glass", StringComparison.Ordinal))
        {
            return SecurityAuditCategories.Login;
        }

        if (action.StartsWith("panel.sensitive", StringComparison.Ordinal)
            || action.StartsWith("auth.", StringComparison.Ordinal))
        {
            return SecurityAuditCategories.Auth;
        }

        return SecurityAuditCategories.Change;
    }

    private static IReadOnlyList<string> CategoryPrefixes(string category)
        => category switch
        {
            SecurityAuditCategories.Login =>
                ["panel.login", "panel.logout", "panel.session", "panel.break_glass"],
            SecurityAuditCategories.Auth => ["panel.sensitive", "auth."],
            _ => [],
        };
}
