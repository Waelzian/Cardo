# 服务器遥测 ClickHouse 迁移方案

> 状态：accepted（2026-12-07，80 GiB 遥测空间）。决策见 [ADR-0052](adr/0052-server-telemetry-clickhouse-ingest.md)；P1–P6 代码与 ClickHouse DDL 已落地，本机构建与冒烟通过；P0 10k 容量基线待在真实规模环境执行。
> 目标：10,000+ 节点、单控制面实例；迁移完成后 PostgreSQL 不再承担遥测样本与分钟聚合。

## 1. 范围与非目标

**范围**

- 原始 15s 样本、1min rollup、历史/最新样本查询、告警指标评估、指标保留策略。
- 遥测摄取链路的批量化与背压，以及迁移期双写/灰度和回滚。

**非目标**

- 不迁移 `server_agents` 心跳表、命令/任务、文件与终端台账、告警规则/事件。
- 不解决控制面多实例/HA；Agent 会话路由另行立项。
- 不改变 `ServerMetricSampleResponse` / `ServerTelemetryResponse` 的 HTTP 契约，前端无需改动。

## 2. 容量与存储估算

| 项目 | 计算 | 结果 |
|---|---|---|
| 上报 RPC | 10,000 节点 / 5s | ~2,000 次/s |
| 原始样本 | 10,000 × 4 行/min | ~667 行/s，5,760 万行/天 |
| 1min rollup | 10,000 × 1,440 行/天 | 1,440 万行/天，90 天约 13 亿行 |
| 原始存储 | 约 2–4 GB/天（压缩后估算） | 3 天 6–12 GB；7 天 15–30 GB |
| 1min rollup | 约 0.6–1.2 GB/天（估算） | 30 天 18–36 GB；90 天 55–110 GB |
| 5min rollup（可选分层） | 约 0.2–0.4 GB/天（估算） | 90 天 18–36 GB |

以上为规划值，Phase 0 用 1k/5k/10k 合成上报实测校准；不得直接套用到生产容量。

**80 GB 预算（2026-12-07 约束）**

- `1min rollup` 保留 90 天仅 rollup 就需 55–110 GB，**80 GB 不够**；必须缩短 1min 保留或增加 5min 长期层。
- 可行组合：raw 3 天 + 1min 30 天 ≈ 25–49 GB；再加 5min 90 天 ≈ 43–85 GB（高位会被守卫裁剪）。
- 初始建议：`RawSampleDays=3`、`RollupDays=30`（1min）、`MaxBytes=80 GiB`、守卫清理到 90%、`MinRawDays=2`、`MinRollupDays=14`。
- 若“90 天历史”是硬需求：增加 5min 层并降低 1min 保留，或扩容；不能靠守卫在 80 GB 内保住 90 天 1min 数据。

## 3. ClickHouse 表结构

数据库沿用 `cardo`；DDL 由部署工具执行，控制面运行时只有 INSERT/SELECT 权限。

### 3.1 原始样本

```sql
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
    disks Array(Tuple(mount String, device String, total UInt64, used UInt64)),
    disk_max_used_percent Float64,
    uptime_seconds UInt64,
    process_count UInt32,
    ingested_at DateTime DEFAULT now()
)
ENGINE = MergeTree
PARTITION BY toDate(sampled_at)
ORDER BY (server_id, sampled_at)
TTL toDateTime(sampled_at) + INTERVAL 7 DAY DELETE
SETTINGS index_granularity = 8192;
```

- 网络 JSON 扁平为 `net_*_bytes_total`：API 只需要总量与派生速率，减少 JSON 解析与存储。
- `disks` 保留逐挂载点明细供磁盘图与详情使用；`disk_max_used_percent` 在写入前算好，供告警直接使用。
- TTL 的 `7 DAY` 来自 `Server:Retention:RawSampleDays`，部署时用 `ALTER TABLE ... MODIFY TTL` 对齐配置。

### 3.2 1min rollup（AggregatingMergeTree + 物化视图）

```sql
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
TTL toDateTime(bucket_at) + INTERVAL 90 DAY DELETE;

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
```

- 聚合状态可合并，迟到样本插入新 part 后由后台 merge 或查询期 `-Merge` 自然吸收；**不需要水位线、回补任务或 `ON CONFLICT`**。
- 查询历史用 `avgMerge(...) / maxMerge(...) / argMaxMerge(...)`，按 `(server_id, bucket_at)` 分组。
- 物化视图随原始表插入触发；摄取 worker 按 1–2s 批量写入，避免小块过多。

## 4. 摄取流水线

```
ReportTelemetry (unary, 2,000/s)
  ├─ 校验 serverId / 证书
  ├─ 计算 15s 落库样本（网络速率用内存基线）
  ├─ 若详情页在观看：写 1s 实时窗口（现有门控）
  └─ 入队（有界 Channel）
        ├─ 代理状态：ConcurrentDictionary 覆盖为最新
        └─ 样本批次：Channel<ServerMetricReport[]>
              ↓ 单例 worker，1–2s 或达到批量阈值
        ├─ PostgreSQL：一条 UNNEST 批量 UPSERT server_agents（含 connected_at 规则）
        └─ ClickHouse：JSONEachRow gzip 批量 INSERT raw（物化视图自动聚合）
```

关键约束：

- **ACK 语义**：RPC 在确认入队后返回；面板崩溃最多丢失一个刷新批次（约 1s）。这是把 2,000 次/s 数据库事务降为每秒 1–2 次批处理的代价，需在验收中明确记录。
- **背压而非丢弃**：样本队列有界（建议 20k 批次，约 10s 缓冲）；队列满时 `ReportAsync` 等待，代理侧超时后重试。禁止静默丢样本；worker 写 ClickHouse 失败时指数退避并保留批次。
- **心跳合并**：`server_agents` 按 server 只保留最新状态，批量 UPSERT；在线状态最多滞后一个 flush 周期（1–2s），仍由 `last_heartbeat_at` 派生。
- **速率基线内存化**：`ConcurrentDictionary<Guid, (DateTime SampledAt, long Rx, long Tx)>`，TTL/淘汰与现有 15 分钟窗口一致；重启后首个批次没有基线，沿用代理瞬时值或 0。
- **实时窗口不变**：`ServerLiveTelemetryBuffer` 仍是单实例内存结构，查看租约与淘汰逻辑保留。

配置项（新增）：

```
Server:Telemetry:Store = postgres | dual | clickhouse
Server:Telemetry:ReadStore = postgres | clickhouse
Server:Telemetry:ClickHouse:Url / Database / Username / Password
Server:Telemetry:Ingest:QueueCapacity / FlushIntervalMs / MaxBatchRows
Server:Telemetry:Storage:MaxBytes / MinRawDays / MinRollupDays / GuardIntervalMinutes
```

`MaxBytes` 指两张遥测表压缩后的磁盘字节，不是内存；示例（按 80 GiB 预算）：

```
Server:Telemetry:Storage:
  MaxBytes: 85899345920        # 80 GiB；可用环境变量覆盖，部署时配置
  MinRawDays: 2
  MinRollupDays: 14
  GuardIntervalMinutes: 10
```

ClickHouse 凭据只允许 `INSERT/SELECT` 到 `cardo.server_metric_*`；口令走环境变量，不落日志。

## 5. 查询与告警改造

- **历史/最新样本**：`ServerAgentRuntimeStore.GetSamplesAsync/GetLatestSampleAsync` 改为 ClickHouse 查询，映射回现有 `ServerMetricRow`。最新样本按 `(server_id, sampled_at)` 主键倒序 LIMIT 1。
- **实时序列**：仍走内存窗口，不查 ClickHouse。
- **告警评估**：按指标生成一条查询，取回作用域内全部节点的最近 N 个分钟桶：

```sql
SELECT server_id, bucket_at, avgMerge(cpu_avg) AS value
FROM cardo.server_metric_rollups
WHERE server_id IN (...) AND bucket_at >= {from} AND bucket_at <= {to}
GROUP BY server_id, bucket_at
ORDER BY server_id, bucket_at DESC
LIMIT {expected} BY server_id;
```

  磁盘指标改为 `maxMerge(disk_max_used_percent_max)`，不再解析 JSON；缺桶与 `StaleAfter` 判定保留现有语义。避免逐节点查询，规则作用域为全体时一次取回 10k × 5 行。

## 6. 容量上限与紧急清理

`MaxBytes` 指两张遥测表在磁盘上的压缩字节（`system.parts.bytes_on_disk` 汇总），不是内存；ClickHouse 内存由 `max_server_memory_usage` / `max_memory_usage` 单独配置，两者互不替代。

ClickHouse 的 `TTL` 只能按时间或列值触发，**没有“表大小超过 X 就删最旧数据”的原生能力**；`system.disks` 的 `keep_free_space_bytes` 只会在磁盘将满时拒绝写入，不会清理。因此采用两层：

1. **主机制：容量预算反推 TTL**
   - 用 `Server:Telemetry:Storage:MaxBytes` 除以实测日增（Phase 0 校准），得到可保留天数，部署时写入两表 TTL。
   - 例：预算 150 GB、raw 3 GB/天、rollup 1 GB/天 → raw 7 天、rollup 约 90 天；预算下降则同步下调 TTL。
   - 优点：可预测、无竞争、不依赖运行时 DDL；正常路径不会触发删除。

2. **兜底：容量守卫（默认开启，可配置关闭）**
   - 单例后台任务每 `GuardIntervalMinutes`（默认 10）查询 `system.parts` 汇总两张表的 `bytes_on_disk`。
   - 超过 `MaxBytes` 时，按分区从旧到新执行 `ALTER TABLE ... DROP PARTITION`，直到回到上限的 90% 以下（留出抖动余量）。
   - 删除顺序：先 raw 最旧分区，再 rollup 最旧分区；每轮最多删 N 个分区并限速，避免一次性磁盘 IO 抖动。
   - 硬约束：
     - 不删包含 `now()` 的分区；
     - raw 保留不低于 `MinRawDays`（默认 2 天），rollup 保留不低于 `MinRollupDays`（默认 14 天）；
     - 达到最小保留期仍超限时停止删除，写 `storage_capacity_exceeded` 告警/审计并每轮记录，交人工扩容；
     - 守卫使用独立 ClickHouse 账号（仅 `ALTER DROP PARTITION` + `SELECT system.*`），与在线读写的 `INSERT/SELECT` 账号分离；
     - 单实例用 PostgreSQL advisory lock 防重入，为未来多实例留出安全边界。
   - 审计：每次删除记录表名、分区、字节数、触发水位；平台审计动作 `server.telemetry.partition_dropped`（`actorType=system`）。

3. **预警**：两表总量达到 `MaxBytes` 的 80% 与 95% 时分别告警；守卫触发清理本身也发一条告警，避免“静默瘦身”。

4. **部署时配置**：`MaxBytes` 从配置/环境变量读取，默认 80 GiB；守卫每轮用 `IOptionsMonitor` 取当前值，调低上限下一轮生效。调高上限不会自动延长 TTL——TTL 是建表/迁移时按预算写入的 DDL，扩容需在新部署中执行 `ALTER TABLE ... MODIFY TTL`。

行为说明：触发守卫意味着**实际保留短于配置 TTL**，但不会短于 `MinRawDays`/`MinRollupDays`；需要更长保留只能扩大 `MaxBytes` 或降低采样/rollup 精度（例如 1min 保留 30 天 + 5min 长期分层）。

## 7. 迁移阶段与验收

| 阶段 | 内容 | 验收 |
|---|---|---|
| P0 容量基线 | 合成 1k/5k/10k 代理上报；记录 PG CPU/IO、队列深度、CH 写入延迟 | 形成容量表；确认 10k 下 PG 心跳批量化后 CPU < 50% |
| P1 基础设施 | CH 表/MV/账号、容量守卫、配置、摄取 worker 骨架（`Store=postgres` 不启用） | 现网行为不变；构造超限数据时只删最旧整日分区，且不突破 `MinRawDays`/`MinRollupDays` |
| P2 心跳批量化 | 代理状态合并 + 单条 UNNEST UPSERT；速率基线内存化 | 在线状态滞后 ≤2s；网络速率与现网一致 |
| P3 双写 | `Store=dual`，raw 同时写 CH；影子读对比 N 台节点 | 每分钟行数一致；avg/max 误差在浮点容差内；持续 24h |
| P4 切读 | `ReadStore=clickhouse`，历史/最新接口切 CH | 1h/6h/24h 曲线与 PG 基线一致；p95 < 300ms |
| P5 告警切读 | 告警评估改查 CH | 24h 内 fired/resolved 与 PG 基线一致；评估周期 <30s |
| P6 切写与收尾 | `Store=clickhouse`；停 PG 指标写入、分区服务与保留清理；PG 表只读保留 30 天 | 无 409/断点；30 天后归档/删除表与旧代码 |

回滚：任一阶段把 `Store`/`ReadStore` 切回 `postgres`；双写期 PG 始终是最新数据源，P6 之前不删除 PG 指标表。

**本机启用/验证**

1. `tools/dev-up.ps1` 启动 ClickHouse；`deploy/clickhouse/init.sql` 会创建两张遥测表与物化视图。
2. `tools/dev-start.ps1` 已注入 `Server__Telemetry__ClickHouse__Password`；把 `Server:Telemetry:Store` 改为 `dual`、`ReadStore` 改为 `clickhouse` 后重启 Host。
3. 打开节点详情的 10m/1h/24h 遥测：dual 期间 PG/CH 各写一份；切读后历史曲线来自 ClickHouse。
4. `Store=postgres` 时 worker 仍批量写 PG（验证背压与心跳）；`Store=clickhouse` 时 PG 指标表停止写入，由 CH TTL/容量守卫负责保留。
5. 容量守卫仅在 dual/clickhouse 下运行；本机把 `Storage:MaxBytes` 调小并构造多日分区可验证只删最旧整日分区、不突破最小保留期。

## 8. 运行指标

- 摄取：队列深度、每秒入队/出队、批量行数、ACK 等待时间、背压次数。
- 落库：PG 批量 UPSERT 耗时、CH INSERT 耗时与失败率、重试次数、最老未落库样本年龄。
- 查询：历史/最新接口 p95、告警评估周期、CH 慢查询数。
- 数据完整性：每节点每分钟 rollup 行数、24h 缺桶检测（沿用告警 `data_unavailable`）。

## 9. 风险与待确认

1. ClickHouse 成为遥测 Tier-1：不可用时历史/告警降级，实时、命令、终端、文件不受影响；需要运维接受。
2. 1min rollup 90 天在 10k 节点约 13 亿行，仅 rollup 估算 55–110 GB，**80 GB 预算放不下**；默认先按 raw 3 天 + 1min 30 天，90 天历史需增加 5min 长期层或扩容，Phase 0 实测后定稿。
3. 面板崩溃最多丢失约 1s 样本（ACK 语义）；若不可接受，需要改为写前落盘队列或缩短 flush 间隔。
4. 单控制面实例是前提；多实例 HA 需要另行设计 Agent 会话路由与命令泵选主。
5. 本地开发 ClickHouse 容器内存仅 1g，只能验证功能与 SQL，不能作为 10k 容量依据。
6. 已给定 `MaxBytes=80 GiB`；`MinRawDays=2`、`MinRollupDays=14` 尚待确认。守卫触发后历史长度会短于 TTL，属于有意的容量换保留取舍。
