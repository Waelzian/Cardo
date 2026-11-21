-- 迁移校验：计数、外键完整性、标识符规则与运行态清空。
-- 任一检查失败都会抛异常，psql 以非零状态退出。

\set ON_ERROR_STOP on

DO $$
DECLARE
    mismatch text;
BEGIN
    SELECT string_agg(format('%s(目标 %s / 源 %s)', name, target_count, source_count), ', ')
    INTO mismatch
    FROM (
        SELECT 'users' AS name,
               (SELECT count(*) FROM identity.users) AS target_count,
               (SELECT count(*) FROM legacy_identity.users) AS source_count
        UNION ALL SELECT 'credentials',
               (SELECT count(*) FROM identity.credentials),
               (SELECT count(*) FROM legacy_identity.credentials)
        UNION ALL SELECT 'passkeys',
               (SELECT count(*) FROM identity.passkeys),
               (SELECT count(*) FROM legacy_identity.passkeys)
        UNION ALL SELECT 'user_groups',
               (SELECT count(*) FROM identity.user_groups),
               (SELECT count(*) FROM legacy_identity.user_groups)
        UNION ALL SELECT 'group_members',
               (SELECT count(*) FROM identity.group_members),
               (SELECT count(*) FROM legacy_identity.group_members)
        UNION ALL SELECT 'roles',
               (SELECT count(*) FROM identity.roles),
               (SELECT count(*) FROM legacy_identity.roles)
        UNION ALL SELECT 'role_permissions',
               (SELECT count(*) FROM identity.role_permissions),
               (SELECT count(*) FROM legacy_identity.role_permissions)
        UNION ALL SELECT 'role_assignments',
               (SELECT count(*) FROM identity.role_assignments),
               (SELECT count(*) FROM legacy_identity.role_assignments)
        UNION ALL SELECT 'one_time_tokens',
               (SELECT count(*) FROM identity.one_time_tokens),
               (SELECT count(*) FROM legacy_identity.one_time_tokens)
        UNION ALL SELECT 'clients',
               (SELECT count(*) FROM oidc.clients),
               (SELECT count(*) FROM legacy_oidc.clients)
        UNION ALL SELECT 'client_redirect_uris',
               (SELECT count(*) FROM oidc.client_redirect_uris),
               (SELECT count(*) FROM legacy_oidc.client_redirect_uris)
        UNION ALL SELECT 'client_secrets',
               (SELECT count(*) FROM oidc.client_secrets),
               (SELECT count(*) FROM legacy_oidc.client_secrets)
        UNION ALL SELECT 'client_allowed_resources',
               (SELECT count(*) FROM oidc.client_allowed_resources),
               (SELECT count(*) FROM legacy_oidc.client_allowed_resources)
        UNION ALL SELECT 'client_allowed_scopes',
               (SELECT count(*) FROM oidc.client_allowed_scopes),
               (SELECT count(*) FROM legacy_oidc.client_allowed_scopes)
        UNION ALL SELECT 'resources',
               (SELECT count(*) FROM oidc.resources),
               (SELECT count(*) FROM legacy_oidc.resources)
        UNION ALL SELECT 'scopes',
               (SELECT count(*) FROM oidc.scopes),
               (SELECT count(*) FROM legacy_oidc.scopes)
        UNION ALL SELECT 'consents',
               (SELECT count(*) FROM oidc.consents),
               (SELECT count(*) FROM legacy_oidc.consents)
        UNION ALL SELECT 'signing_keys',
               (SELECT count(*) FROM oidc.signing_keys),
               (SELECT count(*) FROM legacy_oidc.signing_keys)
        UNION ALL SELECT 'platform_settings',
               (SELECT count(*) FROM platform.platform_settings),
               (SELECT count(*) FROM legacy_platform.platform_settings)
        UNION ALL SELECT 'audit_events',
               (SELECT count(*) FROM platform.audit_events),
               (SELECT count(*) FROM legacy_platform.audit_logs)
    ) counts
    WHERE target_count <> source_count;

    IF mismatch IS NOT NULL THEN
        RAISE EXCEPTION '迁移计数不一致：%', mismatch;
    END IF;
END $$;

DO $$
DECLARE
    problems text;
BEGIN
    SELECT string_agg(problem, '; ') INTO problems
    FROM (
        SELECT format('资源标识符仍为旧前缀：%s', identifier) AS problem
        FROM oidc.resources
        WHERE identifier NOT LIKE 'urn:cardo:resource:%'
        UNION ALL
        SELECT format('凭据引用不存在的用户：%s', id)
        FROM identity.credentials c
        WHERE NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.id = c.user_id)
        UNION ALL
        SELECT format('角色分配引用不存在的角色：%s', id)
        FROM identity.role_assignments ra
        WHERE NOT EXISTS (SELECT 1 FROM identity.roles r WHERE r.id = ra.role_id)
        UNION ALL
        SELECT format('同意记录引用不存在的客户端：%s', id)
        FROM oidc.consents c
        WHERE NOT EXISTS (SELECT 1 FROM oidc.clients cl WHERE cl.id = c.client_id)
        UNION ALL
        SELECT format('客户端允许资源引用不存在的资源：%s', client_id)
        FROM oidc.client_allowed_resources ar
        WHERE NOT EXISTS (SELECT 1 FROM oidc.resources r WHERE r.id = ar.resource_id)
    ) checks;

    IF problems IS NOT NULL THEN
        RAISE EXCEPTION '迁移完整性检查失败：%', problems;
    END IF;
END $$;

DO $$
DECLARE
    runtime_rows bigint;
BEGIN
    SELECT (SELECT count(*) FROM identity.sessions)
         + (SELECT count(*) FROM identity.authorization_requests)
         + (SELECT count(*) FROM identity.authorization_codes)
         + (SELECT count(*) FROM identity.access_tokens)
         + (SELECT count(*) FROM identity.refresh_tokens)
         + (SELECT count(*) FROM identity.device_codes)
    INTO runtime_rows;

    IF runtime_rows <> 0 THEN
        RAISE EXCEPTION '运行态数据未清空，仍有 % 行；迁移后应强制重新登录。', runtime_rows;
    END IF;
END $$;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM platform.platform_settings WHERE key = 'platform.initialized_at') THEN
        RAISE EXCEPTION '缺少 platform.initialized_at，平台会处于未初始化状态。';
    END IF;

    IF EXISTS (
        SELECT 1 FROM oidc.signing_keys WHERE private_key_protected IS NULL) THEN
        RAISE EXCEPTION '存在没有私钥的签名密钥。';
    END IF;
END $$;

SELECT 'migration validation passed' AS result;
