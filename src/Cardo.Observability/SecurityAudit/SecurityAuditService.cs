using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Cardo.Observability.Contracts;
using Cardo.Observability.GatewayLogs;
using Cardo.Observability.Infrastructure;
using Cardo.Platform;
using Cardo.Platform.Observability;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.SecurityAudit;

/// <summary>
/// 联邦审计聚合：鉴权、查询归一化、源适配器分发、查询审计与降级。
/// 不做 ETL、不集中写入、不跨源 JOIN。
/// </summary>
public sealed class SecurityAuditService(
    OperationsAuditAdapter operations,
    IIdentityAuditSource identity,
    ClickHouseLogStore gateway,
    AuditEventWriter audit,
    CardoMetrics metrics,
    IOptions<SecurityAuditOptions> options,
    ILogger<SecurityAuditService> logger)
{
    private readonly SecurityAuditOptions _options = options.Value;

    public async Task<SecurityAuditPage> QueryAsync(
        SecurityAuditQuery query,
        AuditActor actor,
        CancellationToken cancellationToken)
    {
        var normalized = SecurityAuditQuerySupport.Normalize(query, _options);
        var started = Stopwatch.GetTimestamp();

        try
        {
            var page = await QueryCoreAsync(normalized, cancellationToken);
            await TryWriteQueryAuditAsync(
                normalized,
                actor,
                page.Items.Count,
                Stopwatch.GetElapsedTime(started),
                "success",
                cancellationToken);
            metrics.Increment(
                "cardo_security_audit_queries_total",
                "Security audit queries by source and result",
                ("source", normalized.Source),
                ("result", "success"));
            return page;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // 源库与审计库可能是同一个实例；审计写入失败不能掩盖原始错误。
            await TryWriteQueryAuditAsync(
                normalized,
                actor,
                0,
                Stopwatch.GetElapsedTime(started),
                "failure",
                cancellationToken);
            metrics.Increment(
                "cardo_security_audit_queries_total",
                "Security audit queries by source and result",
                ("source", normalized.Source),
                ("result", "failure"));

            if (ex is BusinessErrorException)
            {
                throw;
            }

            throw new BusinessErrorException(
                503,
                $"{normalized.Source}_unavailable",
                "审计来源暂不可用。");
        }
    }

    public async Task<SecurityAuditSourcesResponse> GetSourcesAsync(CancellationToken cancellationToken)
    {
        var operationsStatus = ProbeAsync(
            SecurityAuditSources.Operations,
            SecurityAuditCoverage.Complete,
            () => operations.ProbeAsync(cancellationToken),
            cancellationToken);
        var identityStatus = ProbeAsync(
            SecurityAuditSources.Identity,
            SecurityAuditCoverage.Complete,
            () => ProbeIdentityAsync(cancellationToken),
            cancellationToken);
        var gatewayStatus = ProbeAsync(
            SecurityAuditSources.Gateway,
            SecurityAuditCoverage.Sampled,
            () => gateway.ProbeAsync(cancellationToken),
            cancellationToken);

        await Task.WhenAll(operationsStatus, identityStatus, gatewayStatus);

        return new SecurityAuditSourcesResponse(
            [operationsStatus.Result, identityStatus.Result, gatewayStatus.Result]);
    }

    private async Task<SecurityAuditSourceStatus> ProbeAsync(
        string source,
        string coverage,
        Func<Task<SecurityAuditSourceStatus>> probe,
        CancellationToken cancellationToken)
    {
        try
        {
            return await probe();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "探测审计来源 {Source} 失败。", source);

            return new SecurityAuditSourceStatus(
                source,
                false,
                coverage,
                _options.OperationsRetentionDays,
                "probe_failed");
        }
    }

    public async Task<string> ExportCsvAsync(
        SecurityAuditQuery query,
        AuditActor actor,
        CancellationToken cancellationToken)
    {
        var normalized = SecurityAuditQuerySupport.Normalize(query, _options);
        var rows = new List<SecurityAuditEvent>();
        string? cursor = null;

        while (true)
        {
            var page = await QueryCoreAsync(
                normalized with { Cursor = cursor, Limit = 200 },
                cancellationToken);

            rows.AddRange(page.Items);

            if (rows.Count > _options.ExportMaxRows)
            {
                throw BusinessErrorException.Invalid(
                    "export_too_large",
                    $"单次导出最多 {_options.ExportMaxRows} 行，请缩小时间范围。");
            }

            if (!page.HasMore || page.NextCursor is null)
            {
                break;
            }

            // 防御：来源返回 hasMore 但游标不前进时不能无限循环。
            if (string.Equals(page.NextCursor, cursor, StringComparison.Ordinal))
            {
                throw new BusinessErrorException(
                    503,
                    $"{normalized.Source}_cursor_stalled",
                    "审计来源分页游标未推进，已中止导出。");
            }

            cursor = page.NextCursor;
        }

        await audit.WriteAsync(
            "security_audit.exported",
            actor.Id,
            actor.Name,
            "audit_source",
            normalized.Source,
            JsonSerializer.Serialize(new
            {
                rows = rows.Count,
                from = normalized.From,
                to = normalized.To,
            }),
            actor.IpAddress,
            cancellationToken);

        metrics.Increment(
            "cardo_security_audit_exports_total",
            "Security audit exports",
            ("source", normalized.Source));

        var builder = new StringBuilder();
        builder.AppendLine(
            "occurred_at,source,category,actor_type,actor_id,actor_name,action,target_type,target_id,result,correlation_id,coverage,details");

        foreach (var item in rows)
        {
            builder.Append(Csv(item.OccurredAt.ToString("O", CultureInfo.InvariantCulture)))
                .Append(',').Append(Csv(item.Source))
                .Append(',').Append(Csv(item.Category))
                .Append(',').Append(Csv(item.Actor.Type))
                .Append(',').Append(Csv(item.Actor.Id))
                .Append(',').Append(Csv(item.Actor.Name))
                .Append(',').Append(Csv(item.Action))
                .Append(',').Append(Csv(item.Target.Type))
                .Append(',').Append(Csv(item.Target.Id))
                .Append(',').Append(Csv(item.Result))
                .Append(',').Append(Csv(item.CorrelationId))
                .Append(',').Append(Csv(item.Coverage))
                .Append(',').Append(Csv(item.Details?.GetRawText()))
                .AppendLine();
        }

        return builder.ToString();
    }

    private async Task<SecurityAuditPage> QueryCoreAsync(
        SecurityAuditQuery query,
        CancellationToken cancellationToken)
        => query.Source switch
        {
            SecurityAuditSources.Operations => await operations.QueryAsync(query, cancellationToken),
            SecurityAuditSources.Identity => await identity.QueryAsync(query, cancellationToken),
            SecurityAuditSources.Gateway => await gateway.QueryAsync(
                new GatewayLogQuery(
                    query.From,
                    query.To,
                    query.Cursor,
                    query.Limit,
                    query.Action,
                    query.Result,
                    query.GatewayId,
                    query.RouteId,
                    query.RequestId,
                    query.Status,
                    query.Reason),
                cancellationToken),
            _ => throw BusinessErrorException.Invalid("invalid_source", "未知的审计来源。"),
        };

    private async Task WriteQueryAuditAsync(
        SecurityAuditQuery query,
        AuditActor actor,
        int returned,
        TimeSpan duration,
        string result,
        CancellationToken cancellationToken)
    {
        await audit.WriteAsync(
            "security_audit.queried",
            actor.Id,
            actor.Name,
            "audit_source",
            query.Source,
            JsonSerializer.Serialize(new
            {
                filters = new
                {
                    action = query.Action,
                    actor_id = query.ActorId,
                    result = query.Result,
                    category = query.Category,
                    gateway_id = query.GatewayId,
                    route_id = query.RouteId,
                    request_id = query.RequestId,
                    status = query.Status,
                    reason = query.Reason,
                    from = query.From,
                    to = query.To,
                },
                returned,
                duration_ms = (int)duration.TotalMilliseconds,
            }),
            actor.IpAddress,
            cancellationToken,
            result: result);
    }

    private async Task<SecurityAuditSourceStatus> ProbeIdentityAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await identity.ProbeAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new SecurityAuditSourceStatus(
                SecurityAuditSources.Identity,
                false,
                SecurityAuditCoverage.Complete,
                _options.OperationsRetentionDays,
                "idp_unavailable");
        }
    }

    private async Task TryWriteQueryAuditAsync(
        SecurityAuditQuery query,
        AuditActor actor,
        int returned,
        TimeSpan duration,
        string result,
        CancellationToken cancellationToken)
    {
        try
        {
            await WriteQueryAuditAsync(query, actor, returned, duration, result, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "写入安全审计查询记录失败：source={Source}", query.Source);
        }
    }

    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        // 防 CSV 公式注入：Excel 会执行以 = + - @ 或控制字符开头的单元格。
        var safe = value;
        if (safe[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            safe = "'" + safe;
        }

        if (safe.IndexOfAny([',', '"', '\r', '\n']) < 0)
        {
            return safe;
        }

        return "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
