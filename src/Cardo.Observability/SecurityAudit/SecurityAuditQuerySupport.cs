using Cardo.Observability.Contracts;
using Cardo.Observability.Infrastructure;
using Cardo.Shared.Abstractions;

namespace Cardo.Observability.SecurityAudit;

internal static class SecurityAuditQuerySupport
{
    public static SecurityAuditQuery Normalize(SecurityAuditQuery query, SecurityAuditOptions options)
    {
        if (!SecurityAuditSources.IsValid(query.Source))
        {
            throw BusinessErrorException.Invalid("invalid_source", "未知的审计来源。");
        }

        if (query.Category is { } category && !SecurityAuditCategories.IsValid(category))
        {
            throw BusinessErrorException.Invalid("invalid_category", "未知的审计分类。");
        }

        var to = query.To == default ? DateTimeOffset.UtcNow : query.To;
        var from = query.From == default
            ? to.AddHours(-options.DefaultRangeHours)
            : query.From;

        if (from > to)
        {
            throw BusinessErrorException.Invalid("invalid_range", "from 不能晚于 to。");
        }

        var maxRange = query.Source == SecurityAuditSources.Gateway
            ? TimeSpan.FromDays(Math.Min(options.MaxRangeDays, 31))
            : TimeSpan.FromDays(options.MaxRangeDays);

        if (to - from > maxRange)
        {
            throw BusinessErrorException.Invalid(
                "range_too_large",
                $"单次查询时间范围不能超过 {maxRange.TotalDays:0} 天。");
        }

        var limit = query.Limit <= 0 ? options.DefaultLimit : query.Limit;
        limit = Math.Clamp(limit, 1, options.MaxLimit);

        return query with
        {
            From = from,
            To = to,
            Limit = limit,
            Action = CleanFilter(query.Action, 128, "action"),
            Result = CleanFilter(query.Result, 64, "result"),
            GatewayId = CleanFilter(query.GatewayId, 128, "gateway_id"),
            RouteId = CleanFilter(query.RouteId, 256, "route_id"),
            RequestId = CleanFilter(query.RequestId, 256, "request_id"),
            Reason = CleanFilter(query.Reason, 128, "reason"),
        };
    }

    private static string? CleanFilter(string? value, int maxLength, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw BusinessErrorException.InvalidField(
                "invalid_filter",
                field,
                $"{field} 长度不能超过 {maxLength} 个字符。");
        }

        return trimmed;
    }

    public static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        if (value.IndexOfAny([',', '"', '\r', '\n']) < 0)
        {
            return value;
        }

        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
