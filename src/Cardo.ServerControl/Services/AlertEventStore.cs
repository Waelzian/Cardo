using Cardo.Data.Entities;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Dapper;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Npgsql;

namespace Cardo.ServerControl.Services;

/// <summary>告警事件查询（Dapper 只读，按开始时间游标分页）。</summary>
public sealed class AlertEventStore(
    NpgsqlDataSource dataSource,
    IEnvironmentContext envContext)
{
    private const string SelectSql = """
        SELECT e.id, e.rule_id, r.name AS rule_name, e.server_id, s.name AS server_name,
               e.metric, e.comparator, e.threshold, e.observed_value, e.state,
               e.started_at, e.last_evaluated_at, e.resolved_at, e.last_notified_at, e.notify_error
        FROM platform.alert_events e
        JOIN platform.alert_rules r ON r.id = e.rule_id
        JOIN server.servers s ON s.id = e.server_id
        """;

    public async Task<AlertEventListResponse> ListAsync(
        string? state,
        int? limit,
        string? cursor,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(state)
            && state is not (AlertStates.Firing or AlertStates.Resolved))
        {
            throw BusinessErrorException.Invalid("validation_failed", "告警状态过滤值不合法。");
        }

        var take = ServerPaging.Normalize(limit);
        var position = ServerCursor.ParseOrThrow(cursor);

        var sql = SelectSql + """

            WHERE e.environment_id = @environmentId
              AND (@state::text IS NULL OR e.state = @state)
              AND (@cursorTime::timestamptz IS NULL
                   OR (e.started_at, e.id) < (@cursorTime::timestamptz, @cursorId::uuid))
            ORDER BY e.started_at DESC, e.id DESC
            LIMIT @take
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = (await connection.QueryAsync<AlertEventRow>(new CommandDefinition(
                sql,
                new
                {
                    environmentId = envContext.EnvironmentId,
                    state = string.IsNullOrWhiteSpace(state) ? null : state,
                    cursorTime = position?.Timestamp,
                    cursorId = position?.Id,
                    take = take + 1,
                },
                cancellationToken: cancellationToken)))
            .ToList();

        var nextCursor = ServerPaging.NextCursor(
            rows,
            take,
            x => ServerTime.ToOffset(x.StartedAt),
            x => x.Id);
        if (rows.Count > take)
        {
            rows.RemoveAt(take);
        }

        return new AlertEventListResponse(rows.Select(ToResponse).ToList(), nextCursor);
    }

    private static AlertEventResponse ToResponse(AlertEventRow row)
        => new(
            row.Id,
            row.RuleId,
            row.RuleName,
            row.ServerId,
            row.ServerName,
            row.Metric,
            row.Comparator,
            row.Threshold,
            row.ObservedValue,
            row.State,
            ServerTime.ToOffset(row.StartedAt),
            ServerTime.ToOffset(row.LastEvaluatedAt),
            ServerTime.ToOffset(row.ResolvedAt),
            ServerTime.ToOffset(row.LastNotifiedAt),
            row.NotifyError);

    /// <summary>Dapper 行对象统一用 DateTime；timestamptz 由 Npgsql 映射为 UTC DateTime。</summary>
    public sealed record AlertEventRow(
        Guid Id,
        Guid RuleId,
        string RuleName,
        Guid ServerId,
        string ServerName,
        string Metric,
        string Comparator,
        double Threshold,
        double ObservedValue,
        string State,
        DateTime StartedAt,
        DateTime LastEvaluatedAt,
        DateTime? ResolvedAt,
        DateTime? LastNotifiedAt,
        string? NotifyError);
}
