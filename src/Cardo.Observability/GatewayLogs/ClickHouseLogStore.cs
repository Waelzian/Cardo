using System.Globalization;
using System.Text;
using Cardo.Observability.Contracts;
using Cardo.Observability.Infrastructure;
using Cardo.Observability.SecurityAudit;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.GatewayLogs;

/// <summary>
/// ClickHouse 只读查询。只拼固定 SQL 片段，过滤值全部走 HTTP 参数占位符；
/// 不接受客户端原始 SQL/LogQL，也不把日志写回控制面 PostgreSQL。
/// </summary>
public sealed class ClickHouseLogStore(
    HttpClient http,
    IOptions<GatewayLogStoreOptions> options,
    ILogger<ClickHouseLogStore> logger) : IGatewayLogStore
{
    private readonly GatewayLogStoreOptions _options = options.Value;

    public bool Enabled => _options.Enabled;

    public async Task<SecurityAuditPage> QueryAsync(
        GatewayLogQuery query,
        CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            throw BusinessErrorException.Conflict(
                "log_store_disabled",
                "网关日志存储未启用。");
        }

        var take = Math.Clamp(query.Limit, 1, _options.MaxLimit);
        var parameters = new Dictionary<string, string?>
        {
            ["param_p_from"] = FormatDateTime(query.From),
            ["param_p_to"] = FormatDateTime(query.To),
            ["param_p_limit"] = (take + 1).ToString(CultureInfo.InvariantCulture),
            ["readonly"] = "1",
            ["max_execution_time"] = Math.Max(1, _options.QueryTimeoutMs / 1000)
                .ToString(CultureInfo.InvariantCulture),
            ["max_result_rows"] = (take + 1).ToString(CultureInfo.InvariantCulture),
            ["max_threads"] = "2",
            ["max_memory_usage"] = "134217728",
            ["default_format"] = "JSONEachRow",
        };

        var where = new StringBuilder(
            "occurred_at >= {p_from:DateTime64(3)} AND occurred_at < {p_to:DateTime64(3)}");

        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            where.Append(" AND event_type = {p_action:String}");
            parameters["param_p_action"] = query.Action.Trim();
        }

        if (!string.IsNullOrWhiteSpace(query.Result))
        {
            where.Append(" AND result = {p_result:String}");
            parameters["param_p_result"] = query.Result.Trim();
        }

        if (!string.IsNullOrWhiteSpace(query.GatewayId))
        {
            where.Append(" AND gateway_id = {p_gateway:String}");
            parameters["param_p_gateway"] = query.GatewayId.Trim();
        }

        if (!string.IsNullOrWhiteSpace(query.RouteId))
        {
            where.Append(" AND route_id = {p_route:String}");
            parameters["param_p_route"] = query.RouteId.Trim();
        }

        if (!string.IsNullOrWhiteSpace(query.RequestId))
        {
            where.Append(" AND request_id = {p_request:String}");
            parameters["param_p_request"] = query.RequestId.Trim();
        }

        if (query.Status is { } status)
        {
            where.Append(" AND status = {p_status:UInt16}");
            parameters["param_p_status"] = status.ToString(CultureInfo.InvariantCulture);
        }

        if (!string.IsNullOrWhiteSpace(query.Reason))
        {
            where.Append(" AND reason = {p_reason:String}");
            parameters["param_p_reason"] = query.Reason.Trim();
        }

        if (!string.IsNullOrWhiteSpace(query.Cursor))
        {
            if (!AuditCursorCodec.TryDecode(query.Cursor, out var cursor) || cursor is null)
            {
                throw BusinessErrorException.Invalid("invalid_cursor", "审计查询游标不合法。");
            }

            where.Append(
                " AND (occurred_at < {p_cursor_at:DateTime64(3)}"
                + " OR (occurred_at = {p_cursor_at:DateTime64(3)} AND id < {p_cursor_id:String}))");
            parameters["param_p_cursor_at"] = FormatDateTime(cursor.At);
            parameters["param_p_cursor_id"] = cursor.Id;
        }

        var sql = $$"""
            SELECT id,
                   toUnixTimestamp64Milli(occurred_at) AS occurred_at_ms,
                   gateway_id, route_id, event_type, plane, result, reason, status,
                   method, path, client_id, subject, token_hash_prefix, refresh,
                   latency_ms, sample_rate, window_count, suppressed, request_id,
                   coverage, details
            FROM {{_options.Database}}.{{_options.Table}}
            WHERE {{where}}
            ORDER BY occurred_at DESC, id DESC
            LIMIT {p_limit:UInt32}
            FORMAT JSONEachRow
            """;

        var body = await PostAsync(sql, parameters, cancellationToken);
        var rows = GatewayLogMapper.ParseRows(body);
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
            await PostAsync(
                "SELECT 1 FORMAT JSONEachRow",
                new Dictionary<string, string?>
                {
                    ["max_execution_time"] = "2",
                    ["max_threads"] = "1",
                },
                cancellationToken);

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

    private async Task<string> PostAsync(
        string sql,
        IReadOnlyDictionary<string, string?> parameters,
        CancellationToken cancellationToken)
    {
        var url = QueryHelpers.AddQueryString(_options.Url.TrimEnd('/'), parameters);
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(sql, Encoding.UTF8, "text/plain"),
        };

        if (!string.IsNullOrWhiteSpace(_options.Username))
        {
            request.Headers.Add("X-ClickHouse-User", _options.Username);
        }

        if (!string.IsNullOrWhiteSpace(_options.Password))
        {
            request.Headers.Add("X-ClickHouse-Key", _options.Password);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(_options.QueryTimeoutMs));

        try
        {
            using var response = await http.SendAsync(request, timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                // 失败响应体可能回显 SQL 与过滤参数；只记录状态与长度，避免日志泄露查询细节。
                logger.LogWarning(
                    "ClickHouse 查询失败：status={Status} bodyLength={BodyLength}",
                    (int)response.StatusCode,
                    body.Length);

                throw new BusinessErrorException(
                    503,
                    "log_store_unavailable",
                    "网关日志存储查询失败。");
            }

            return body;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BusinessErrorException(
                503,
                "log_store_unavailable",
                "网关日志存储查询超时。");
        }
        catch (HttpRequestException)
        {
            throw new BusinessErrorException(
                503,
                "log_store_unavailable",
                "网关日志存储暂不可用。");
        }
    }

    private static string FormatDateTime(DateTimeOffset value)
        => value.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
}
