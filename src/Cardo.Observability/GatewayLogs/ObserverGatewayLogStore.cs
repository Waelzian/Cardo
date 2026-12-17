using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Observability.Contracts;
using Cardo.Observability.Infrastructure;
using Cardo.Observability.SecurityAudit;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.GatewayLogs;

/// <summary>
/// VictoriaLogs 只读查询适配器（经 observe-gateway /query/logs/*）。
/// 只构造受控 LogsQL 过滤表达式，不接受客户端原始查询语句。
/// </summary>
public sealed class ObserverGatewayLogStore(
    HttpClient http,
    IOptions<GatewayLogStoreOptions> options,
    ILogger<ObserverGatewayLogStore> logger) : IGatewayLogStore
{
    private readonly GatewayLogStoreOptions _options = options.Value;

    public bool Enabled => _options.Enabled;

    public async Task<SecurityAuditPage> QueryAsync(
        GatewayLogQuery query,
        CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            throw BusinessErrorException.Conflict("log_store_disabled", "网关日志存储未启用。");
        }

        var take = Math.Clamp(query.Limit, 1, _options.MaxLimit);
        var effectiveTo = query.To;

        if (!string.IsNullOrWhiteSpace(query.Cursor))
        {
            if (!AuditCursorCodec.TryDecode(query.Cursor, out var cursor) || cursor is null)
            {
                throw BusinessErrorException.Invalid("invalid_cursor", "审计查询游标不合法。");
            }

            if (cursor.At < effectiveTo)
            {
                effectiveTo = cursor.At;
            }
        }

        if (effectiveTo <= query.From)
        {
            return EmptyPage();
        }

        var filter = BuildLogsQl(query, query.From, effectiveTo, take + 1);
        var url = QueryHelpers.AddQueryString(
            _options.Url.TrimEnd('/') + "/query/logs/select/logsql/query",
            new Dictionary<string, string?>
            {
                ["query"] = filter,
            });

        var body = await SendGetAsync(url, cancellationToken);
        var rows = ParseRows(body);
        var hasMore = rows.Count > take;
        var page = rows.Take(take).ToList();
        var items = page.Select(GatewayLogMapper.ToEvent).ToList();
        var nextCursor = hasMore && page.Count > 0
            ? AuditCursorCodec.Encode(page[^1].OccurredAt, page[^1].Id)
            : null;

        return new SecurityAuditPage(
            SecurityAuditSources.Gateway,
            1,
            items,
            nextCursor,
            hasMore,
            SecurityAuditCoverage.Sampled,
            _options.RetentionDays,
            []);
    }

    public async Task<SecurityAuditSourceStatus> ProbeAsync(CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            return new SecurityAuditSourceStatus(
                SecurityAuditSources.Gateway,
                false,
                SecurityAuditCoverage.Sampled,
                _options.RetentionDays,
                "log_store_disabled");
        }

        try
        {
            var url = _options.Url.TrimEnd('/') + "/health/ready";
            await SendGetAsync(url, cancellationToken);
            return new SecurityAuditSourceStatus(
                SecurityAuditSources.Gateway,
                true,
                SecurityAuditCoverage.Sampled,
                _options.RetentionDays,
                null);
        }
        catch (BusinessErrorException)
        {
            return new SecurityAuditSourceStatus(
                SecurityAuditSources.Gateway,
                false,
                SecurityAuditCoverage.Sampled,
                _options.RetentionDays,
                "log_store_unavailable");
        }
    }

    private static string BuildLogsQl(GatewayLogQuery q, DateTimeOffset from, DateTimeOffset to, int limit)
    {
        var sb = new StringBuilder("source:gateway_log");
        sb.Append(" _time:[")
          .Append(from.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture))
          .Append(", ")
          .Append(to.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture))
          .Append(')');

        AppendExact(sb, "event_type", q.Action);
        AppendExact(sb, "result", q.Result);
        AppendExact(sb, "gateway_id", q.GatewayId);
        AppendExact(sb, "route_id", q.RouteId);
        AppendExact(sb, "request_id", q.RequestId);
        AppendExact(sb, "reason", q.Reason);
        if (q.Status is { } status)
        {
            sb.Append(" status:").Append(status.ToString(CultureInfo.InvariantCulture));
        }

        sb.Append(" | sort by (_time desc) | limit ").Append(limit.ToString(CultureInfo.InvariantCulture));
        return sb.ToString();
    }

    private static void AppendExact(StringBuilder sb, string field, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        var escaped = raw.Trim().Replace("\\", "\\\\").Replace("\"", "\\\"");
        sb.Append(' ').Append(field).Append(":\"").Append(escaped).Append('"');
    }

    private async Task<string> SendGetAsync(string url, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrWhiteSpace(_options.BearerToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.BearerToken.Trim());
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(500, _options.QueryTimeoutMs)));

        try
        {
            using var response = await http.SendAsync(request, timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "VictoriaLogs 网关日志查询失败：status={Status} bodyLength={BodyLength}",
                    (int)response.StatusCode,
                    body.Length);
                throw new BusinessErrorException(503, "log_store_unavailable", "网关日志存储查询失败。");
            }

            return body;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BusinessErrorException(503, "log_store_unavailable", "网关日志存储查询超时。");
        }
        catch (HttpRequestException)
        {
            throw new BusinessErrorException(503, "log_store_unavailable", "网关日志存储暂不可用。");
        }
    }

    private static List<GatewayLogRow> ParseRows(string body)
    {
        var rows = new List<GatewayLogRow>();
        foreach (var line in body.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            var occurredAt = ReadTime(root, "occurred_at") ?? ReadTime(root, "_time") ?? DateTimeOffset.UtcNow;
            var path = ReadStr(root, "path");
            if (string.IsNullOrEmpty(path))
            {
                path = ReadStr(root, "_msg");
            }

            var id = ReadStr(root, "id");
            if (string.IsNullOrEmpty(id))
            {
                id = occurredAt.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
            }

            rows.Add(new GatewayLogRow(
                id,
                occurredAt,
                ReadStr(root, "gateway_id"),
                ReadStr(root, "route_id"),
                ReadStr(root, "event_type"),
                ReadStr(root, "plane"),
                ReadStr(root, "result"),
                ReadStr(root, "reason"),
                (int)ReadLong(root, "status"),
                ReadStr(root, "method"),
                path,
                ReadStr(root, "client_id"),
                ReadStr(root, "subject"),
                ReadStr(root, "token_hash_prefix"),
                ReadStr(root, "refresh"),
                ReadLong(root, "latency_ms"),
                ReadDouble(root, "sample_rate", 1.0),
                ReadLong(root, "window_count"),
                ReadLong(root, "suppressed"),
                ReadStr(root, "request_id"),
                ReadStr(root, "coverage"),
                ReadStr(root, "details")));
        }

        return rows;
    }

    private SecurityAuditPage EmptyPage() => new(
        SecurityAuditSources.Gateway, 1, [], null, false,
        SecurityAuditCoverage.Sampled, _options.RetentionDays, []);

    private static string ReadStr(JsonElement root, string name)
        => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? string.Empty
            : string.Empty;

    private static DateTimeOffset? ReadTime(JsonElement root, string name)
        => root.TryGetProperty(name, out var v)
           && v.ValueKind == JsonValueKind.String
           && DateTimeOffset.TryParse(v.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dt)
            ? dt
            : null;

    private static long ReadLong(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var v))
        {
            return 0;
        }
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n))
        {
            return n;
        }
        if (v.ValueKind == JsonValueKind.String
            && long.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }
        return 0;
    }

    private static double ReadDouble(JsonElement root, string name, double fallback)
    {
        if (!root.TryGetProperty(name, out var v))
        {
            return fallback;
        }
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var n))
        {
            return n;
        }
        if (v.ValueKind == JsonValueKind.String
            && double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }
        return fallback;
    }
}
