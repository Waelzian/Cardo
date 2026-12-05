-- Cardo 网关日志存储。只存采样/聚合后的事件，不存控制面审计。
-- 保留 30 天，按天分区；控制面只读查询，不写回 PostgreSQL。
CREATE DATABASE IF NOT EXISTS cardo;

CREATE TABLE IF NOT EXISTS cardo.gateway_logs
(
    id String,
    occurred_at DateTime64(3, 'UTC'),
    gateway_id LowCardinality(String),
    route_id String,
    event_type LowCardinality(String),
    plane LowCardinality(String),
    result LowCardinality(String),
    reason LowCardinality(String),
    status UInt16,
    method LowCardinality(String),
    path String,
    client_id String,
    subject String,
    token_hash_prefix String,
    refresh LowCardinality(String),
    latency_ms UInt32,
    sample_rate Float32,
    window_count UInt32,
    suppressed UInt32,
    request_id String,
    coverage LowCardinality(String),
    details String,
    inserted_at DateTime64(3, 'UTC') DEFAULT now64(3)
)
ENGINE = MergeTree
PARTITION BY toDate(occurred_at)
ORDER BY (gateway_id, occurred_at, id)
TTL toDateTime(occurred_at) + INTERVAL 30 DAY
SETTINGS index_granularity = 8192;

ALTER TABLE cardo.gateway_logs
    ADD INDEX IF NOT EXISTS idx_request_id request_id TYPE bloom_filter GRANULARITY 4;

ALTER TABLE cardo.gateway_logs
    ADD INDEX IF NOT EXISTS idx_route_id route_id TYPE bloom_filter GRANULARITY 4;

-- 实时大屏流表：24 小时 TTL；只供 /api/observability/realtime-map 使用。
-- 与 30 天审计表分开，允许记录 real-ip 后的客户端地址用于 Geo 飞线与单 IP 拉黑；
-- 不导出、不写应用日志。见 docs/adr/0050-realtime-traffic-map.md。
CREATE TABLE IF NOT EXISTS cardo.gateway_access_stream
(
    occurred_at DateTime64(3, 'UTC'),
    gateway_id LowCardinality(String),
    route_id LowCardinality(String),
    client_ip String,
    status UInt16,
    reject_reason LowCardinality(String),
    request_path String,
    sample_rate Float32 DEFAULT 1,
    inserted_at DateTime64(3, 'UTC') DEFAULT now64(3)
)
ENGINE = MergeTree
PARTITION BY toDate(occurred_at)
ORDER BY (occurred_at, gateway_id, status)
TTL toDateTime(occurred_at) + INTERVAL 24 HOUR DELETE
SETTINGS index_granularity = 8192;
