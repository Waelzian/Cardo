using System.Text.Json;
using Dapper;
using Npgsql;

namespace Cardo.Identity.Stores;

/// <summary>设备码存储。轮询用条件更新实现 slow_down，兑换用原子 UPDATE 消费。</summary>
public sealed partial class DeviceCodeStore
{
    private const string SelectColumns = """
        id, device_code_hash, user_code, client_id, user_id, sid, scope, granted_scope,
        resource_identifier, status, interval_seconds, last_polled_at,
        offline_access_granted, auth_time, amr::text AS amr_json, created_at,
        expires_at, approved_at
        """;

    private readonly NpgsqlDataSource dataSource;

    public DeviceCodeStore(NpgsqlDataSource dataSource)
    {
        this.dataSource = dataSource;
    }

    public async Task<bool> CreateAsync(DeviceCodeRecord record, CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO identity.device_codes
                (id, device_code_hash, user_code, client_id, user_id, sid, scope,
                 granted_scope, resource_identifier, status, interval_seconds,
                 last_polled_at, offline_access_granted, auth_time, amr, created_at,
                 expires_at, approved_at)
            VALUES
                (@Id, @DeviceCodeHash, @UserCode, @ClientId, @UserId, @Sid, @Scope,
                 @GrantedScope, @ResourceIdentifier, @Status, @IntervalSeconds,
                 @LastPolledAt, @OfflineAccessGranted, @AuthTime, CAST(@Amr AS jsonb),
                 @CreatedAt, @ExpiresAt, @ApprovedAt)
            ON CONFLICT (id) DO NOTHING
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        try
        {
            return await connection.ExecuteAsync(new CommandDefinition(
                sql,
                ToParameters(record),
                cancellationToken: cancellationToken)) > 0;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return false;
        }
    }

    public async Task<DeviceCodeRecord?> FindByUserCodeAsync(
        string normalizedUserCode,
        CancellationToken cancellationToken)
    {
        const string sql = $"""
            SELECT {SelectColumns}
            FROM identity.device_codes
            WHERE user_code = @userCode
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            sql,
            new { userCode = normalizedUserCode },
            cancellationToken: cancellationToken));

        return row?.ToRecord();
    }

    public async Task<DeviceCodeRecord?> FindByDeviceCodeHashAsync(
        string deviceCodeHash,
        string clientId,
        CancellationToken cancellationToken)
    {
        const string sql = $"""
            SELECT {SelectColumns}
            FROM identity.device_codes
            WHERE device_code_hash = @deviceCodeHash
              AND client_id = @clientId
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition(
            sql,
            new { deviceCodeHash, clientId },
            cancellationToken: cancellationToken));

        return row?.ToRecord();
    }

    public async Task<bool> ApproveAsync(
        Guid id,
        Guid userId,
        Guid sid,
        DateTimeOffset authTime,
        IReadOnlyList<string> amr,
        string grantedScope,
        bool offlineAccessGranted,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE identity.device_codes
            SET status = 'approved',
                user_id = @userId,
                sid = @sid,
                auth_time = @authTime,
                amr = CAST(@Amr AS jsonb),
                granted_scope = @grantedScope,
                offline_access_granted = @offlineAccessGranted,
                approved_at = now()
            WHERE id = @id
              AND status = 'pending'
              AND expires_at > now()
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new
            {
                id,
                userId,
                sid,
                authTime,
                Amr = JsonSerializer.Serialize(amr),
                grantedScope,
                offlineAccessGranted,
            },
            cancellationToken: cancellationToken)) > 0;
    }

    public async Task<bool> DenyAsync(Guid id, CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE identity.device_codes
            SET status = 'denied'
            WHERE id = @id AND status = 'pending' AND expires_at > now()
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(
            sql,
            new { id },
            cancellationToken: cancellationToken)) > 0;
    }

    private static object ToParameters(DeviceCodeRecord record) => new
    {
        record.Id,
        record.DeviceCodeHash,
        record.UserCode,
        record.ClientId,
        record.UserId,
        record.Sid,
        record.Scope,
        record.GrantedScope,
        record.ResourceIdentifier,
        record.Status,
        record.IntervalSeconds,
        record.LastPolledAt,
        record.OfflineAccessGranted,
        record.AuthTime,
        Amr = JsonSerializer.Serialize(record.Amr),
        record.CreatedAt,
        record.ExpiresAt,
        record.ApprovedAt,
    };
}
