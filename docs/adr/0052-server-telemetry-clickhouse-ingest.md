# 服务器遥测迁移 ClickHouse 与批量摄取

> 状态：accepted（2026-12-07，用户确认 80 GiB 遥测空间）。目标规模 10,000+ 节点、单控制面实例。P1–P6 代码已落地并通过构建与本机 ClickHouse 冒烟；P0 10k 容量基线待在真实规模环境执行。本 ADR 只调整服务器遥测数据面，不改变 Node、命令、终端、文件台账的归属。

## 背景

- 现状：`Cardo.ServerControl` 在代理每次 5s 上报时同步写 PostgreSQL：`server.server_agents` 逐服务器 UPSERT、`server.server_metric_samples` 批量 INSERT；另有每分钟 rollup 任务、按日分区维护与分区清理。
- 目标负载：10,000 节点 × 5s 上报 = 约 2,000 次 RPC/s；落库 15s 原始样本约 667 行/s（5,760 万行/天）；1min rollup 90 天约 13 亿行。
- 瓶颈：PostgreSQL 当前承担高频心跳 UPSERT、时序写入、范围聚合与分区 DDL，属于“台账库兼职时序库”；索引和批量化只能推迟上限，不能改变职责错配。
- 平台已有 ClickHouse（`cardo` 库、`gateway_logs`、实时大屏流表）与“无观看者不查询”的按需查询先例；服务器遥测属于同一类高写入、按时间范围聚合的数据。

## 决定

1. **职责拆分**：PostgreSQL 只保留 Node 清单、代理心跳状态、命令/任务、文件与终端台账、告警规则与事件；原始遥测样本与 1min rollup 迁移到 ClickHouse。迁移完成后 PostgreSQL 不再写入或读取这两张表。
2. **表引擎**：原始样本用 `MergeTree`，按 `toDate(sampled_at)` 分区、`ORDER BY (server_id, sampled_at)`，网络累计计数器扁平为两列，磁盘用 `Array(Tuple(...))`；rollup 用 `AggregatingMergeTree` + 物化视图，以 `avgState/maxState/argMaxState` 保存可合并状态。迟到样本由状态合并自然吸收，不再需要水位线与回补任务。
3. **摄取流水线**：`ReportTelemetry` 只做校验、1s 实时窗口门控与入队；单例后台 worker 按 1–2s 或固定行数批量落库：
   - 心跳/代理状态按 server 合并为最新值，单条 `UNNEST` 批量 UPSERT 进 PostgreSQL；
   - 15s 原始样本批量写入 ClickHouse；
   - RPC 在“确认入队”后返回 ACK，面板崩溃最多丢一个刷新批次（约 1s），换取 2,000 RPC/s 下不再产生 2,000 次数据库事务。
4. **吞吐基线内存化**：派生网络速率所需的“上一采样点计数器”改为进程内按 server 保存（约 10k × 100B），不再为每个上报批次查询 ClickHouse/PostgreSQL。
5. **查询面**：历史曲线、最新样本与回放查询改查 ClickHouse；10 分钟 1s 实时序列仍来自 `ServerLiveTelemetryBuffer`，窗口门控机制不变。
6. **告警评估**：按指标/规则批量查询 ClickHouse 的 rollup 状态，一次取回作用域内所有节点，再在内存中做持续时长与缺桶判定；保留现有 `data_unavailable` 语义，不再逐节点查询。
7. **保留与容量上限**：原始样本与 rollup 的 TTL 直接落在 ClickHouse 表定义上，沿用 `Server:Retention` 的 `RawSampleDays`/`RollupDays`；另设容量守卫，按两表总字节上限从最旧分区开始 `DROP PARTITION`，并受最小保留期与“不删当前分区”约束。迁移完成后删除 PostgreSQL 指标分区服务与指标表清理逻辑。
8. **灰度开关**：新增 `Server:Telemetry:Store = postgres | dual | clickhouse`。迁移期双写、影子读对比，切读通过后关闭 PostgreSQL 写入；回滚只需切回 `postgres`。
9. **非目标**：不引入 Kafka/NATS 等外部消息队列；不把 `server_agents`、命令与告警事件迁出 PostgreSQL；不解决控制面多实例/HA（Agent 会话路由仍是独立课题）。

## 考虑过的替代方案

- **继续 PostgreSQL + 索引/分区优化**：每分区补 `(bucket_at)` 索引、搜索补 `pg_trgm`、批量 UPSERT，可把上限推到数千节点；但 10k 节点的心跳写入、时序压缩与 90 天聚合仍由台账库承担，且分区 DDL/清理会持续争抢写入。否决为长期方案，仅作为迁移前的止血。
- **TimescaleDB**：压缩与连续聚合合适，但需引入扩展与新运维面；平台已有 ClickHouse，重复建设。否决。
- **Redis 保存心跳/在线状态**：能降低 PostgreSQL 写入，但把在线状态变成 Tier-0 依赖，且历史与分析仍需时序库。否决；心跳批量化后 PostgreSQL 足够。
- **Kafka/NATS + 独立消费者**：吞吐与解耦最好，但单控制面实例下运维成本过高。保留为未来多实例演进选项。
- **保持逐批同步写、只加批量 SQL**：仍无法消除 2,000 次/秒的 RPC 内数据库往返，峰值抖动会直接反馈给代理。否决。

## 后果

- ClickHouse 从“可选可观测存储”变为服务器遥测的 Tier-1 依赖：ClickHouse 不可用时历史曲线与告警评估降级，但实时窗口、命令、终端、文件操作不受影响。
- 双写期 PostgreSQL 与 ClickHouse 写入叠加，时间应尽量短；影子读对比通过后立即切读。
- 需要新增摄取队列深度、批量落库延迟、ClickHouse 写入失败率、告警查询耗时等指标；队列满时对代理形成背压而不是静默丢弃。
- 容量守卫是破坏性操作：必须有最小保留期、审计、80% 预警与“只删整日分区”的硬约束；触发清理意味着实际保留短于配置 TTL。
- `MaxBytes` 是磁盘存储上限而非内存，由部署配置写入（默认 80 GiB）。80 GiB 不足以支撑 10k 节点 1min rollup 90 天，部署时需选择更短的 1min 保留或增加 5min 长期层。
- 迁移方案、容量估算、表结构、阶段验收与回滚步骤见[服务器遥测 ClickHouse 迁移方案](../服务器遥测-ClickHouse迁移方案.md)。
- 本 ADR 修订 [ADR-0014](0014-observability-postgres-rollup.md) 中“服务器遥测用 PostgreSQL 汇总”的部分；网关日志、平台指标与可观测性其余决策不变。
