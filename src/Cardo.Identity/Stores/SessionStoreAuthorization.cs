using Dapper;
using Npgsql;

namespace Cardo.Identity.Stores;

public sealed partial class SessionStore
{
    /// <summary>
    /// 统一会话判定用的单次查询：会话 + 用户状态 + TOTP/Passkey 因子存在性。
    /// 不过滤撤销或过期，由调用方区分失效原因。
    /// </summary>
    public async Task<SessionAuthorizationRecord?> FindForAuthorizationAsync(
        Guid sid,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT s.sid, s.handle, s.user_id, s.ip, s.user_agent, s.device, s.browser, s.os,
                   s.auth_method, s.amr::text AS amr_json, s.created_at, s.last_seen_at,
                   s.expires_at, s.absolute_expires_at, s.elevated_at, s.elevated_method,
                   s.revoked_at,
                   u.id AS auth_user_id,
                   u.user_name AS user_name,
                   u.display_name AS display_name,
                   u.email AS email,
                   u.status AS user_status,
                   u.mfa_required AS mfa_required,
                   (u.email_verified_at IS NOT NULL) AS email_verified,
                   u.updated_at AS user_updated_at,
                   EXISTS (
                       SELECT 1 FROM identity.credentials c
                       WHERE c.user_id = s.user_id AND c.type = 'totp'
                   ) AS has_totp,
                   EXISTS (
                       SELECT 1 FROM identity.passkeys p
                       WHERE p.user_id = s.user_id AND p.mfa_eligible
                   ) AS has_passkey
            FROM identity.sessions s
            LEFT JOIN identity.users u ON u.id = s.user_id
            WHERE s.sid = @sid
            """;


        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<SessionAuthorizationRow>(new CommandDefinition(
            sql,
            new { sid },
            cancellationToken: cancellationToken));

        return row?.ToAuthorizationRecord();
    }

    private sealed class SessionAuthorizationRow : SessionRow
    {
        public Guid? AuthUserId { get; set; }

        public string? UserName { get; set; }

        public string? DisplayName { get; set; }

        public string? Email { get; set; }

        public string? UserStatus { get; set; }

        public bool? MfaRequired { get; set; }

        public bool EmailVerified { get; set; }

        public DateTimeOffset? UserUpdatedAt { get; set; }

        public bool HasTotp { get; set; }

        public bool HasPasskey { get; set; }

        public SessionAuthorizationRecord ToAuthorizationRecord()
            => new(
                ToRecord(),
                AuthUserId is { } userId && UserStatus is not null
                    ? new AuthUserRecord(
                        userId,
                        UserName ?? string.Empty,
                        DisplayName ?? string.Empty,
                        Email,
                        UserStatus,
                        MfaRequired,
                        EmailVerified,
                        UserUpdatedAt ?? default)
                    : null,
                HasTotp,
                HasPasskey);
    }
}
