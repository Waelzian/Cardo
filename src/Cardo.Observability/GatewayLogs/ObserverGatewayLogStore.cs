using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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
public sealed partial class ObserverGatewayLogStore(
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
        DateTimeOffset? cursorAt = null;
        string? cursorId = null;

        if (!string.IsNullOrWhiteSpace(query.Cursor))
        {
            if (!AuditCursorCodec.TryDecode(query.Cursor, out var cursor) || cursor is null)
            {
                throw BusinessErrorException.Invalid("invalid_cursor", "审计查询游标不合法。");
            }

            cursorAt = cursor.At;
            cursorId = cursor.Id;
            if (cursor.At < effectiveTo)
            {
                effectiveTo = cursor.At;
            }
        }

        if (effectiveTo <= query.From && cursorAt is null)
        {
            return EmptyPage();
        }

        var fetchLimit = Math.Min(2000, take + 501);
        var filter = BuildLogsQl(query, query.From, effectiveTo, fetchLimit, cursorAt is not null);
        var url = QueryHelpers.AddQueryString(
            _options.Url.TrimEnd('/') + "/query/logs/select/logsql/query",
            new Dictionary<string, string?> { ["query"] = filter });

        var body = await SendGetAsync(url, cancellationToken);
        var (rows, warnings) = ParseRows(body);

        var filtered = rows
            .Where(row => cursorAt is null || IsAfterCursor(row, cursorAt.Value, cursorId))
            .OrderByDescending(row => row.OccurredAt)
            .ThenByDescending(row => row.Id, StringComparer.Ordinal)
            .ToList();

        var hasMore = filtered.Count > take;
        var page = filtered.Take(take).ToList();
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
            warnings);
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
            // VictoriaLogs /health 经 observe-gateway 的 /query/logs 前缀转发，只代表日志存储自身可达。
            var url = _options.Url.TrimEnd('/') + "/query/logs/health";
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

    private static bool IsAfterCursor(GatewayLogRow row, DateTimeOffset cursorAt, string? cursorId)
    {
        if (row.OccurredAt < cursorAt)
        {
            return true;
        }

        if (row.OccurredAt > cursorAt)
        {
            return false;
        }

        return string.CompareOrdinal(row.Id, cursorId ?? string.Empty) < 0;
    }

    private static string BuildLogsQl(
        GatewayLogQuery q,
        DateTimeOffset from,
        DateTimeOffset to,
        int limit,
        bool inclusiveEnd)
    {
        var sb = new StringBuilder("source:gateway_log");
        sb.Append(" _time:[")
          .Append(from.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture))
          .Append(", ")
          .Append(to.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture))
          .Append(inclusiveEnd ? "]" : ')');

        AppendExact(sb, "event_type", q.Action);
        AppendExact(sb, "actor_id", q.ActorId);
        AppendExact(sb, "result", q.Result);
        AppendExact(sb, "gateway_id", q.GatewayId);
        AppendExact(sb, "route_id", q.RouteId);
        AppendExact(sb, "request_id", q.RequestId);
        AppendExact(sb, "reason", q.Reason);
        if (q.Status is { } status)
        {
            sb.Append(" status:").Append(status.ToString(CultureInfo.InvariantCulture));
        }

        sb.Append(" | sort by (_time desc, id desc) | limit ")
          .Append(limit.ToString(CultureInfo.InvariantCulture));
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

    private SecurityAuditPage EmptyPage() => new(
        SecurityAuditSources.Gateway, 1, [], null, false,
        SecurityAuditCoverage.Sampled, _options.RetentionDays, []);
}
