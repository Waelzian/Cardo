using System.Text.Json;
using Dapper;
using Npgsql;

namespace Cardo.Identity.Stores;

public sealed partial class SessionStore
{
    public async Task<IReadOnlyList<SessionRecord>> ListActiveAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        const string sql = $"""
            SELECT {SelectColumns}
            FROM identity.sessions
            WHERE user_id = @userId AND revoked_at IS NULL
              AND expires_at > now() AND absolute_expires_at > now()
            ORDER BY last_seen_at DESC
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<SessionRow>(new CommandDefinition(
            sql,
            new { userId },
            cancellationToken: cancellationToken));

        return rows.Select(x => x.ToRecord()).ToList();
    }

    /// <summary>
    /// 会话页可见集合：未撤销且绝对未过期，包含空闲过期但 refresh 仍可用的会话。
    /// 账号切换仍只使用 <see cref="ListActiveAsync"/>。
    /// </summary>
    public async Task<IReadOnlyList<SessionVisibility>> ListVisibleAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        const string sql = $"""
            SELECT {SelectColumns},
                EXISTS (
                    SELECT 1
                    FROM identity.refresh_tokens t
                    WHERE t.sid = identity.sessions.sid
                      AND t.revoked_at IS NULL
                      AND t.used_at IS NULL
                      AND t.expires_at > now()
                ) AS refreshable
            FROM identity.sessions
            WHERE user_id = @userId AND revoked_at IS NULL
              AND absolute_expires_at > now()
            ORDER BY last_seen_at DESC
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<VisibleSessionRow>(new CommandDefinition(
            sql,
            new { userId },
            cancellationToken: cancellationToken));

        return rows
            .Select(x => new SessionVisibility(x.ToRecord(), x.Refreshable))
            .ToList();
    }

    public sealed record SessionVisibility(SessionRecord Session, bool Refreshable);

    internal sealed class VisibleSessionRow : SessionRow
    {
        public bool Refreshable { get; set; }
    }

    internal class SessionRow
    {
        public Guid Sid { get; set; }

        public Guid Handle { get; set; }

        public Guid UserId { get; set; }

        public string? Ip { get; set; }

        public string? UserAgent { get; set; }

        public string? Device { get; set; }

        public string? Browser { get; set; }

        public string? Os { get; set; }

        public string AuthMethod { get; set; } = string.Empty;

        public string? AmrJson { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public DateTimeOffset LastSeenAt { get; set; }

        public DateTimeOffset ExpiresAt { get; set; }

        public DateTimeOffset AbsoluteExpiresAt { get; set; }

        public DateTimeOffset? ElevatedAt { get; set; }

        public string? ElevatedMethod { get; set; }

        public DateTimeOffset? RevokedAt { get; set; }

        public SessionRecord ToRecord()
        {
            string[] amr;
            try
            {
                amr = string.IsNullOrWhiteSpace(AmrJson)
                    ? []
                    : JsonSerializer.Deserialize<string[]>(AmrJson) ?? [];
            }
            catch (JsonException)
            {
                amr = [];
            }

            return new SessionRecord(
                Sid,
                Handle,
                UserId,
                Ip,
                UserAgent,
                Device,
                Browser,
                Os,
                AuthMethod,
                amr,
                CreatedAt,
                LastSeenAt,
                ExpiresAt,
                AbsoluteExpiresAt,
                ElevatedAt,
                ElevatedMethod,
                RevokedAt);
        }
    }
}
