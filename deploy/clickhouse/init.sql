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

-- 服务器遥测原始样本（15s）与 1min rollup。见 docs/adr/0052 与迁移方案。
-- 80 GiB 容量预算下的默认保留：raw 3 天、1min rollup 30 天；
-- 调整保留需同步 ALTER TABLE ... MODIFY TTL，容量守卫只负责紧急清理。
CREATE TABLE IF NOT EXISTS cardo.server_metric_samples
(
    server_id UUID CODEC(ZSTD(1)),
    sampled_at DateTime64(3, 'UTC') CODEC(Delta, ZSTD(1)),
    cpu_percent Float64,
    memory_used_bytes UInt64,
    memory_total_bytes UInt64,
    memory_available_bytes UInt64,
    swap_used_bytes UInt64,
    load_1m Float64,
    load_5m Float64,
    load_15m Float64,
    net_rx_bytes_sec Float64,
    net_tx_bytes_sec Float64,
    net_rx_bytes_total UInt64 CODEC(Delta, ZSTD(1)),
    net_tx_bytes_total UInt64 CODEC(Delta, ZSTD(1)),
    disk_io_read_bytes UInt64 CODEC(Delta, ZSTD(1)),
    disk_io_write_bytes UInt64 CODEC(Delta, ZSTD(1)),
    disks Array(Tuple(String, String, UInt64, UInt64)),
    disk_max_used_percent Float64,
    uptime_seconds UInt64,
    process_count UInt32,
    ingested_at DateTime DEFAULT now()
)
ENGINE = MergeTree
PARTITION BY toDate(sampled_at)
ORDER BY (server_id, sampled_at)
TTL toDateTime(sampled_at) + INTERVAL 3 DAY DELETE
SETTINGS index_granularity = 8192;

CREATE TABLE IF NOT EXISTS cardo.server_metric_rollups
(
    server_id UUID,
    bucket_at DateTime('UTC'),
    cpu_avg AggregateFunction(avg, Float64),
    memory_used_avg AggregateFunction(avg, UInt64),
    memory_total_max AggregateFunction(max, UInt64),
    memory_available_avg AggregateFunction(avg, UInt64),
    swap_used_avg AggregateFunction(avg, UInt64),
    load_1m_avg AggregateFunction(avg, Float64),
    load_5m_avg AggregateFunction(avg, Float64),
    load_15m_avg AggregateFunction(avg, Float64),
    net_rx_sec_avg AggregateFunction(avg, Float64),
    net_tx_sec_avg AggregateFunction(avg, Float64),
    net_rx_total_latest AggregateFunction(argMax, UInt64, DateTime64(3, 'UTC')),
    net_tx_total_latest AggregateFunction(argMax, UInt64, DateTime64(3, 'UTC')),
    disk_io_read_max AggregateFunction(max, UInt64),
    disk_io_write_max AggregateFunction(max, UInt64),
    disks_latest AggregateFunction(argMax, Array(Tuple(String, String, UInt64, UInt64)), DateTime64(3, 'UTC')),
    disk_max_used_percent_max AggregateFunction(max, Float64),
    uptime_seconds_max AggregateFunction(max, UInt64),
    process_count_avg AggregateFunction(avg, UInt32)
)
ENGINE = AggregatingMergeTree
PARTITION BY toDate(bucket_at)
ORDER BY (server_id, bucket_at)
TTL toDateTime(bucket_at) + INTERVAL 30 DAY DELETE;

CREATE MATERIALIZED VIEW IF NOT EXISTS cardo.server_metric_rollups_mv
TO cardo.server_metric_rollups
AS
SELECT
    server_id,
    toStartOfMinute(sampled_at) AS bucket_at,
    avgState(cpu_percent) AS cpu_avg,
    avgState(memory_used_bytes) AS memory_used_avg,
    maxState(memory_total_bytes) AS memory_total_max,
    avgState(memory_available_bytes) AS memory_available_avg,
    avgState(swap_used_bytes) AS swap_used_avg,
    avgState(load_1m) AS load_1m_avg,
    avgState(load_5m) AS load_5m_avg,
    avgState(load_15m) AS load_15m_avg,
    avgState(net_rx_bytes_sec) AS net_rx_sec_avg,
    avgState(net_tx_bytes_sec) AS net_tx_sec_avg,
    argMaxState(net_rx_bytes_total, sampled_at) AS net_rx_total_latest,
    argMaxState(net_tx_bytes_total, sampled_at) AS net_tx_total_latest,
    maxState(disk_io_read_bytes) AS disk_io_read_max,
    maxState(disk_io_write_bytes) AS disk_io_write_max,
    argMaxState(disks, sampled_at) AS disks_latest,
    maxState(disk_max_used_percent) AS disk_max_used_percent_max,
    maxState(uptime_seconds) AS uptime_seconds_max,
    avgState(process_count) AS process_count_avg
FROM cardo.server_metric_samples
GROUP BY server_id, bucket_at;
