using System.Text.Json;
using Dapper;
using Npgsql;

namespace Cardo.Identity.Stores;

public sealed partial class AccessTokenStore
{
    /// <summary>
    /// 统一令牌判定用的单次查询：令牌 + 关联会话 + 用户状态 + MFA 因子存在性。
    /// 不过滤撤销或过期，由 <c>SessionAuthorizationService</c> 统一给出失效原因。
    /// </summary>
    public async Task<AccessTokenAuthorizationRecord?> FindForAuthorizationAsync(
        string tokenHash,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT t.id, t.token_hash, t.client_id, t.user_id AS token_user_id,
                   t.sid AS token_sid, t.resource_identifier, t.scope, t.source,
                   t.family_id, t.authorization_code_id, t.parent_token_id,
                   t.auth_time, t.created_at, t.expires_at, t.revoked_at,
                   s.sid AS session_sid, s.handle AS session_handle, s.user_id AS session_user_id,
                   s.ip AS session_ip, s.user_agent AS session_user_agent, s.device AS session_device,
                   s.browser AS session_browser, s.os AS session_os, s.auth_method AS session_auth_method,
                   s.amr::text AS session_amr_json, s.created_at AS session_created_at,
                   s.last_seen_at AS session_last_seen_at, s.expires_at AS session_expires_at,
                   s.absolute_expires_at AS session_absolute_expires_at,
                   s.elevated_at AS session_elevated_at, s.elevated_method AS session_elevated_method,
                   s.revoked_at AS session_revoked_at,
                   u.id AS auth_user_id, u.user_name AS user_name, u.display_name AS display_name,
                   u.email AS email, u.status AS user_status, u.mfa_required AS mfa_required,
                   (u.email_verified_at IS NOT NULL) AS email_verified,
                   u.updated_at AS user_updated_at,
                   EXISTS (
                       SELECT 1 FROM identity.credentials c
                       WHERE c.user_id = t.user_id AND c.type = 'totp'
                   ) AS has_totp,
                   EXISTS (
                       SELECT 1 FROM identity.passkeys p
                       WHERE p.user_id = t.user_id AND p.mfa_eligible
                   ) AS has_passkey
            FROM identity.access_tokens t
            LEFT JOIN identity.sessions s ON s.sid = t.sid
            LEFT JOIN identity.users u ON u.id = t.user_id
            WHERE t.token_hash = @tokenHash
            """;

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<AuthorizationRow>(new CommandDefinition(
            sql,
            new { tokenHash },
            cancellationToken: cancellationToken));

        return row?.ToAuthorizationRecord();
    }

    private sealed class AuthorizationRow
    {
        public Guid Id { get; set; }
        public string TokenHash { get; set; } = string.Empty;
        public string ClientId { get; set; } = string.Empty;
        public Guid? TokenUserId { get; set; }
        public Guid? TokenSid { get; set; }
        public string ResourceIdentifier { get; set; } = string.Empty;
        public string Scope { get; set; } = string.Empty;
        public string Source { get; set; } = string.Empty;
        public Guid? FamilyId { get; set; }
        public Guid? AuthorizationCodeId { get; set; }
        public Guid? ParentTokenId { get; set; }
        public DateTimeOffset? AuthTime { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public DateTimeOffset? RevokedAt { get; set; }

        public Guid? SessionSid { get; set; }
        public Guid? SessionHandle { get; set; }
        public Guid? SessionUserId { get; set; }
        public string? SessionIp { get; set; }
        public string? SessionUserAgent { get; set; }
        public string? SessionDevice { get; set; }
        public string? SessionBrowser { get; set; }
        public string? SessionOs { get; set; }
        public string? SessionAuthMethod { get; set; }
        public string? SessionAmrJson { get; set; }
        public DateTimeOffset? SessionCreatedAt { get; set; }
        public DateTimeOffset? SessionLastSeenAt { get; set; }
        public DateTimeOffset? SessionExpiresAt { get; set; }
        public DateTimeOffset? SessionAbsoluteExpiresAt { get; set; }
        public DateTimeOffset? SessionElevatedAt { get; set; }
        public string? SessionElevatedMethod { get; set; }
        public DateTimeOffset? SessionRevokedAt { get; set; }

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

        public AccessTokenAuthorizationRecord ToAuthorizationRecord()
        {
            var token = new AccessTokenRecord(
                Id,
                TokenHash,
                ClientId,
                TokenUserId,
                TokenSid,
                ResourceIdentifier,
                Scope,
                Source,
                FamilyId,
                AuthorizationCodeId,
                ParentTokenId,
                AuthTime,
                CreatedAt,
                ExpiresAt,
                RevokedAt);

            SessionRecord? session = null;
            if (SessionSid is { } sid
                && SessionHandle is { } handle
                && SessionUserId is { } sessionUserId
                && SessionCreatedAt is { } sessionCreatedAt
                && SessionLastSeenAt is { } sessionLastSeenAt
                && SessionExpiresAt is { } sessionExpiresAt
                && SessionAbsoluteExpiresAt is { } sessionAbsoluteExpiresAt)
            {
                session = new SessionRecord(
                    sid,
                    handle,
                    sessionUserId,
                    SessionIp,
                    SessionUserAgent,
                    SessionDevice,
                    SessionBrowser,
                    SessionOs,
                    SessionAuthMethod ?? string.Empty,
                    ParseAmr(SessionAmrJson),
                    sessionCreatedAt,
                    sessionLastSeenAt,
                    sessionExpiresAt,
                    sessionAbsoluteExpiresAt,
                    SessionElevatedAt,
                    SessionElevatedMethod,
                    SessionRevokedAt);
            }

            var user = AuthUserId is { } userId && UserStatus is not null
                ? new AuthUserRecord(
                    userId,
                    UserName ?? string.Empty,
                    DisplayName ?? string.Empty,
                    Email,
                    UserStatus,
                    MfaRequired,
                    EmailVerified,
                    UserUpdatedAt ?? default)
                : null;

            return new AccessTokenAuthorizationRecord(token, session, user, HasTotp, HasPasskey);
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
}
