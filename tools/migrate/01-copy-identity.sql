-- 旧库（mc609）→ 新库（cardo）的 IdP 核心数据迁移。
-- 运行方式见 run-migration.ps1；本脚本在目标库执行。
-- 旧库只读：通过 postgres_fdw 读取，不修改旧库。

\set ON_ERROR_STOP on

BEGIN;

CREATE EXTENSION IF NOT EXISTS postgres_fdw;

DROP SERVER IF EXISTS legacy_cardodb CASCADE;
DROP SCHEMA IF EXISTS legacy_identity CASCADE;
DROP SCHEMA IF EXISTS legacy_oidc CASCADE;
DROP SCHEMA IF EXISTS legacy_platform CASCADE;

CREATE SCHEMA legacy_identity;
CREATE SCHEMA legacy_oidc;
CREATE SCHEMA legacy_platform;

CREATE SERVER legacy_cardodb FOREIGN DATA WRAPPER postgres_fdw
    OPTIONS (
        host :'legacy_host',
        port :'legacy_port',
        dbname :'legacy_db',
        connect_timeout '5'
    );

CREATE USER MAPPING FOR CURRENT_USER SERVER legacy_cardodb
    OPTIONS (user :'legacy_user', password :'legacy_password');

IMPORT FOREIGN SCHEMA identity
    LIMIT TO (users, credentials, passkeys, user_groups, group_members, roles,
              role_permissions, role_assignments, one_time_tokens)
    FROM SERVER legacy_cardodb INTO legacy_identity;

IMPORT FOREIGN SCHEMA oidc
    LIMIT TO (clients, client_redirect_uris, client_secrets, client_allowed_resources,
              client_allowed_scopes, resources, scopes, consents, signing_keys)
    FROM SERVER legacy_cardodb INTO legacy_oidc;

IMPORT FOREIGN SCHEMA platform
    LIMIT TO (platform_settings, audit_logs)
    FROM SERVER legacy_cardodb INTO legacy_platform;

-- 迁移只允许落在空库上，避免重复导入或覆盖已有数据。
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM identity.users) THEN
        RAISE EXCEPTION '目标库 identity.users 非空，迁移必须在空库上执行。';
    END IF;
END $$;

-- 身份
INSERT INTO identity.user_groups (id, name, normalized_name, description, created_at, updated_at)
SELECT id, name, normalized_name, description, created_at, updated_at
FROM legacy_identity.user_groups;

INSERT INTO identity.users
    (id, user_name, normalized_user_name, email, normalized_email, display_name,
     created_at, updated_at, last_login_at, status, activated_at, email_verified_at,
     failed_login_count, locked_until, mfa_required)
SELECT id, user_name, normalized_user_name, email, normalized_email, display_name,
       created_at, updated_at, last_login_at, status, activated_at, email_verified_at,
       failed_login_count, locked_until, mfa_required
FROM legacy_identity.users;

INSERT INTO identity.credentials (id, user_id, type, secret, created_at, updated_at, metadata)
SELECT id, user_id, type, secret, created_at, updated_at, metadata
FROM legacy_identity.credentials;

INSERT INTO identity.passkeys
    (id, user_id, credential_id, public_key, sign_count, transports, aaguid, name,
     is_discoverable, created_at, last_used_at)
SELECT id, user_id, credential_id, public_key, sign_count, transports, aaguid, name,
       is_discoverable, created_at, last_used_at
FROM legacy_identity.passkeys;

INSERT INTO identity.group_members (group_id, user_id, joined_at)
SELECT group_id, user_id, joined_at
FROM legacy_identity.group_members;

INSERT INTO identity.roles (id, name, normalized_name, description, is_builtin, created_at, updated_at)
SELECT id, name, normalized_name, description, is_builtin, created_at, updated_at
FROM legacy_identity.roles;

INSERT INTO identity.role_permissions (role_id, permission)
SELECT role_id, permission
FROM legacy_identity.role_permissions;

INSERT INTO identity.role_assignments (id, role_id, user_id, group_id, created_at)
SELECT id, role_id, user_id, group_id, created_at
FROM legacy_identity.role_assignments;

INSERT INTO identity.one_time_tokens
    (id, kind, token_hash, user_id, email, expires_at, used_at, created_at, created_by)
SELECT id, kind, token_hash, user_id, email, expires_at, used_at, created_at, created_by
FROM legacy_identity.one_time_tokens;

-- OIDC：资源标识符统一改成 urn:cardo:resource:<slug>。
INSERT INTO oidc.resources
    (id, identifier, display_name, description, enabled, access_token_lifetime_seconds,
     created_at, updated_at, include_email_claim, include_groups_claim)
SELECT id,
       CASE
           WHEN identifier LIKE 'urn:mc609:resource:%'
               THEN 'urn:cardo:resource:' || substr(identifier, length('urn:mc609:resource:') + 1)
           ELSE identifier
       END,
       display_name, description, enabled, access_token_lifetime_seconds,
       created_at, updated_at, include_email_claim, include_groups_claim
FROM legacy_oidc.resources;

INSERT INTO oidc.scopes
    (id, name, resource_id, display_name, description, is_builtin, created_at, updated_at)
SELECT id, name, resource_id, display_name, description, is_builtin, created_at, updated_at
FROM legacy_oidc.scopes;

INSERT INTO oidc.clients
    (id, client_id, display_name, description, type, enabled, consent_mode, allow_offline_access,
     access_token_lifetime_seconds, id_token_lifetime_seconds, refresh_token_lifetime_days,
     created_at, updated_at)
SELECT id, client_id, display_name, description, type, enabled, consent_mode, allow_offline_access,
       access_token_lifetime_seconds, id_token_lifetime_seconds, refresh_token_lifetime_days,
       created_at, updated_at
FROM legacy_oidc.clients;

INSERT INTO oidc.client_redirect_uris (id, client_id, uri, kind, created_at)
SELECT id, client_id, uri, kind, created_at
FROM legacy_oidc.client_redirect_uris;

INSERT INTO oidc.client_secrets
    (id, client_id, secret_hash, hint, created_at, expires_at, revoked_at, created_by)
SELECT id, client_id, secret_hash, hint, created_at, expires_at, revoked_at, created_by
FROM legacy_oidc.client_secrets;

INSERT INTO oidc.client_allowed_resources (client_id, resource_id, created_at)
SELECT client_id, resource_id, created_at
FROM legacy_oidc.client_allowed_resources;

INSERT INTO oidc.client_allowed_scopes (client_id, scope_id, created_at)
SELECT client_id, scope_id, created_at
FROM legacy_oidc.client_allowed_scopes;

INSERT INTO oidc.consents
    (id, user_id, client_id, resource_id, scope_name, source, granted_at, revoked_at)
SELECT id, user_id, client_id, resource_id, scope_name, source, granted_at, revoked_at
FROM legacy_oidc.consents;

-- 签名私钥原样复制，随后由 tools/Cardo.Migrate 用新密钥环重新保护。
INSERT INTO oidc.signing_keys
    (id, kid, alg, public_jwk, private_key_protected, status, created_at, activated_at,
     retire_at, retired_at)
SELECT id, kid, alg, public_jwk, private_key_protected, status, created_at, activated_at,
       retire_at, retired_at
FROM legacy_oidc.signing_keys;

-- 平台设置与审计
INSERT INTO platform.platform_settings (key, value, updated_at, updated_by)
SELECT key, value, updated_at, updated_by
FROM legacy_platform.platform_settings;

INSERT INTO platform.audit_events
    (id, occurred_at, actor_id, actor_name, action, target_type, target_id, detail, ip_address)
OVERRIDING SYSTEM VALUE
SELECT id, occurred_at, actor_id, actor_name, action, target_type, target_id, detail, ip_address
FROM legacy_platform.audit_logs;

SELECT setval(
    pg_get_serial_sequence('platform.audit_events', 'id'),
    COALESCE((SELECT max(id) FROM platform.audit_events), 0) + 1,
    false);

COMMIT;

SELECT 'users' AS table_name, count(*) AS rows FROM identity.users
UNION ALL SELECT 'credentials', count(*) FROM identity.credentials
UNION ALL SELECT 'passkeys', count(*) FROM identity.passkeys
UNION ALL SELECT 'clients', count(*) FROM oidc.clients
UNION ALL SELECT 'resources', count(*) FROM oidc.resources
UNION ALL SELECT 'scopes', count(*) FROM oidc.scopes
UNION ALL SELECT 'consents', count(*) FROM oidc.consents
UNION ALL SELECT 'signing_keys', count(*) FROM oidc.signing_keys
UNION ALL SELECT 'audit_events', count(*) FROM platform.audit_events
ORDER BY table_name;
