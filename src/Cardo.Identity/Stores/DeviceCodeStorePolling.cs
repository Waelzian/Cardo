using System.Text.Json;
using Dapper;
using Npgsql;

namespace Cardo.Identity.Stores;

public sealed partial class DeviceCodeStore
{
    public async Task<DevicePollResult> PollAsync(
        string deviceCodeHash,
        string clientId,
        CancellationToken cancellationToken)
    {
        var record = await FindByDeviceCodeHashAsync(deviceCodeHash, clientId, cancellationToken);
        if (record is null)
        {
            return new DevicePollResult(DevicePollState.NotFound, null);
        }

        var now = DateTimeOffset.UtcNow;

        if (record.ExpiresAt <= now || record.Status == DeviceCodeStatuses.Expired)
        {
            return new DevicePollResult(DevicePollState.Expired, record);
        }

        switch (record.Status)
        {
            case DeviceCodeStatuses.Approved:
                return new DevicePollResult(DevicePollState.Approved, record);
            case DeviceCodeStatuses.Denied:
                return new DevicePollResult(DevicePollState.Denied, record);
            case DeviceCodeStatuses.Consumed:
                return new DevicePollResult(DevicePollState.Consumed, record);
            case not DeviceCodeStatuses.Pending:
                return new DevicePollResult(DevicePollState.NotFound, record);
        }

        if (record.LastPolledAt is not null
            && now - record.LastPolledAt.Value < TimeSpan.FromSeconds(record.IntervalSeconds))
        {
            const string slowDown = """
                UPDATE identity.device_codes
                SET interval_seconds = interval_seconds + 5, last_polled_at = now()
                WHERE id = @id AND status = 'pending'
                """;

            await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
            await connection.ExecuteAsync(new CommandDefinition(
                slowDown,
                new { id = record.Id },
                cancellationToken: cancellationToken));

            return new DevicePollResult(DevicePollState.SlowDown, record);
        }

        const string touch = """
            UPDATE identity.device_codes
            SET last_polled_at = now()
            WHERE id = @id AND status = 'pending'
            """;

        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        {
            await connection.ExecuteAsync(new CommandDefinition(
                touch,
                new { id = record.Id },
                cancellationToken: cancellationToken));
        }

        return new DevicePollResult(DevicePollState.Pending, record);
    }

    /// <summary>原子消费已批准的设备码；必须在令牌签发事务内执行，并发轮询只有一个能成功。</summary>
    public async Task<DeviceCodeRecord?> TryConsumeAsync(
        string deviceCodeHash,
        string clientId,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        var connection = transaction.Connection
                         ?? throw new InvalidOperationException("令牌事务没有关联连接。");

        const string sql = $"""
            UPDATE identity.device_codes
            SET status = 'consumed'
            WHERE device_code_hash = @deviceCodeHash
              AND client_id = @clientId
              AND status = 'approved'
              AND expires_at > now()
            RETURNING {SelectColumns}
            """;

        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            sql,
            new { deviceCodeHash, clientId },
            transaction,
            cancellationToken: cancellationToken));

        return row?.ToRecord();
    }

    public async Task<int> PurgeExpiredAsync(DateTimeOffset olderThan, CancellationToken cancellationToken)
    {
        const string sql = """
            DELETE FROM identity.device_codes
            WHERE expires_at < @olderThan
               OR (status IN ('consumed', 'denied') AND created_at < @olderThan)
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { olderThan },
            cancellationToken: cancellationToken));
    }

    internal sealed class Row
    {
        public Guid Id { get; set; }
        public string DeviceCodeHash { get; set; } = string.Empty;
        public string UserCode { get; set; } = string.Empty;
        public string ClientId { get; set; } = string.Empty;
        public Guid? UserId { get; set; }
        public Guid? Sid { get; set; }
        public string Scope { get; set; } = string.Empty;
        public string? GrantedScope { get; set; }
        public string? ResourceIdentifier { get; set; }
        public string Status { get; set; } = string.Empty;
        public int IntervalSeconds { get; set; }
        public DateTimeOffset? LastPolledAt { get; set; }
        public bool OfflineAccessGranted { get; set; }
        public DateTimeOffset? AuthTime { get; set; }
        public string? AmrJson { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public DateTimeOffset? ApprovedAt { get; set; }

        public DeviceCodeRecord ToRecord()
            => new(
                Id,
                DeviceCodeHash,
                UserCode,
                ClientId,
                UserId,
                Sid,
                Scope,
                GrantedScope,
                ResourceIdentifier,
                Status,
                IntervalSeconds,
                LastPolledAt,
                OfflineAccessGranted,
                AuthTime,
                ParseAmr(AmrJson),
                CreatedAt,
                ExpiresAt,
                ApprovedAt);
    }

    private static IReadOnlyList<string> ParseAmr(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<string[]>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
