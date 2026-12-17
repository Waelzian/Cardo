using System.Text.Json;
using Cardo.Data;
using Cardo.Identity.Settings;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.Identity.Endpoints;

/// <summary>
/// 联邦审计的 IdP 数据源：游标分页、稳定排序 (occurred_at, id)、统一信封。
/// 只返回身份与登录审计；不暴露用户密码、令牌或密钥。
/// </summary>
public static class InternalAuditEndpoints
{
    private const int DefaultLimit = 50;
    private const int MaxLimit = 200;
    private static readonly TimeSpan MaxRange = TimeSpan.FromDays(31);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static void MapInternalAuditEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/internal/audit/logs", HandleAsync);
    }

    private static async Task<IResult> HandleAsync(
        HttpContext context,
        IOptions<IdpOptions> options,
        IdpDbContext db,
        DateTimeOffset? from,
        DateTimeOffset? to,
        string? cursor,
        int? limit,
        string? action,
        Guid? actor_id,
        string? result,
        string? category,
        string? request_id,
        CancellationToken cancellationToken)
    {
        var denied = InternalApiAuth.Authorize(context, options.Value);
        if (denied is not null)
        {
            return denied;
        }

        var now = DateTimeOffset.UtcNow;
        var rangeEnd = to ?? now;
        var rangeStart = from ?? rangeEnd.Subtract(TimeSpan.FromDays(1));

        if (rangeStart > rangeEnd)
        {
            return Results.BadRequest(new { code = "invalid_range", message = "from 不能晚于 to。" });
        }

        if (rangeEnd - rangeStart > MaxRange)
        {
            return Results.BadRequest(new { code = "range_too_large", message = "单次查询时间范围不能超过 31 天。" });
        }

        var take = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);

        var query = db.IdpAuditEvents
            .AsNoTracking()
            .Where(x => x.OccurredAt >= rangeStart && x.OccurredAt < rangeEnd);

        if (!string.IsNullOrWhiteSpace(action))
        {
            query = query.Where(x => x.Action == action);
        }

        if (actor_id is { } actor)
        {
            query = query.Where(x => x.ActorId == actor);
        }

        if (!string.IsNullOrWhiteSpace(result))
        {
            query = query.Where(x => x.Result == result);
        }

        if (!string.IsNullOrWhiteSpace(request_id))
        {
            query = query.Where(x => x.RequestId == request_id);
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            var prefixes = CategoryPrefixes(category);

            if (prefixes is null)
            {
                return Results.BadRequest(new { code = "invalid_category", message = "未知的审计分类。" });
            }

            query = query.Where(x => prefixes.Any(prefix => x.Action.StartsWith(prefix)));
        }

        if (!string.IsNullOrWhiteSpace(cursor))
        {
            if (!TryDecodeCursor(cursor, out var cursorAt, out var cursorId))
            {
                return Results.BadRequest(new { code = "invalid_cursor", message = "审计查询游标不合法。" });
            }

            query = query.Where(x =>
                x.OccurredAt < cursorAt || (x.OccurredAt == cursorAt && x.Id < cursorId));
        }

        var rows = await query
            .OrderByDescending(x => x.OccurredAt)
            .ThenByDescending(x => x.Id)
            .Take(take + 1)
            .ToListAsync(cancellationToken);

        var hasMore = rows.Count > take;
        var page = rows.Take(take).ToList();

        var items = page.Select(x => new
        {
            id = x.Id.ToString(),
            occurred_at = x.OccurredAt,
            source = "idp",
            category = Categorize(x.Action),
            actor = new
            {
                type = x.ActorType,
                id = x.ActorId?.ToString(),
                name = x.ActorName,
            },
            action = x.Action,
            target = new
            {
                type = x.TargetType,
                id = x.TargetId,
            },
            result = x.Result,
            correlation_id = x.RequestId,
            coverage = "complete",
            details = ParseDetail(x.Detail),
        }).ToList();

        var nextCursor = hasMore && page.Count > 0
            ? EncodeCursor(page[^1].OccurredAt, page[^1].Id)
            : null;

        return Results.Json(new
        {
            source = "identity",
            schema_version = 1,
            items,
            next_cursor = nextCursor,
            has_more = hasMore,
            coverage = "complete",
            retention_days = 365,
            warnings = Array.Empty<string>(),
        }, JsonOptions);
    }

    private static IReadOnlyList<string>? CategoryPrefixes(string category)
        => category switch
        {
            "login" => ["auth.login", "auth.mfa", "auth.passkey", "session."],
            "change" => ["identity.", "user.", "role.", "group.", "client.", "resource.", "scope.", "signing_key."],
            "auth" => ["auth.sensitive", "token.", "auth.consent"],
            _ => null,
        };

    private static string Categorize(string action)
    {
        if (action.StartsWith("auth.", StringComparison.Ordinal))
        {
            return action.Contains("sensitive", StringComparison.Ordinal) ? "auth" : "login";
        }

        if (action.StartsWith("session.", StringComparison.Ordinal))
        {
            return "login";
        }

        return "change";
    }

    private static JsonElement? ParseDetail(string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail))
        {
            return null;
        }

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

    private static string EncodeCursor(DateTimeOffset occurredAt, long id)
    {
        var payload = JsonSerializer.Serialize(new { at = occurredAt, id }, JsonOptions);
        return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(payload))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static bool TryDecodeCursor(string? cursor, out DateTimeOffset occurredAt, out long id)
    {
        occurredAt = default;
        id = 0;

        if (string.IsNullOrWhiteSpace(cursor))
        {
            return false;
        }

        try
        {
            var normalized = cursor.Replace('-', '+').Replace('_', '/');
            var padding = normalized.Length % 4;
            if (padding > 0)
            {
                normalized = normalized.PadRight(normalized.Length + (4 - padding), '=');
            }

            var payload = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(normalized));
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;

            if (!root.TryGetProperty("at", out var at) || !root.TryGetProperty("id", out var idElement))
            {
                return false;
            }

            occurredAt = at.GetDateTimeOffset();
            id = idElement.GetInt64();
            return true;
        }
        catch (Exception ex) when (ex is FormatException or JsonException or InvalidOperationException)
        {
            return false;
        }
    }
}
