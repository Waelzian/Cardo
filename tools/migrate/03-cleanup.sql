-- 迁移完成后移除旧库的 foreign data wrapper 对象。
\set ON_ERROR_STOP on

DROP SERVER IF EXISTS legacy_cardodb CASCADE;
DROP SCHEMA IF EXISTS legacy_identity CASCADE;
DROP SCHEMA IF EXISTS legacy_oidc CASCADE;
DROP SCHEMA IF EXISTS legacy_platform CASCADE;

SELECT 'migration cleanup done' AS result;
