# 联邦审计中心、网关日志管道与自动漂移收敛

> 状态：accepted（2026-12-05）。Phase 5 实施；契约见[Phase 5 契约](../重构-Phase5-审计与可观测契约.md)。

## 背景

平台重构把审计分成三个数据所有者：控制面变更在 `platform.audit_events`，身份与登录在 IdP `idp.audit_events`，网关拒绝日志属于数据面。Phase 1 已提供 IdP 内部审计 API；Phase 2 `cardo-auth` 已在 `ngx.ctx.cardo_auth` 打好事件标签；Phase 3/4 把自动漂移收敛暂缓到 Phase 5。需要在不把数据面海量日志写进控制面库、不做跨源 SQL JOIN 的前提下，给管理员和审计员一个统一查询入口与最低限度的告警闭环。

## 决定

1. **控制面只做联邦聚合器**：新增 `Cardo.Observability`；三个源各自适配、各自游标、各自 `coverage`/`retention_days`。operations 读 `platform.audit_events`，identity 经 Host 服务令牌调 IdP 内部 API，gateway 只读 ClickHouse。控制面不摄入原始日志、不做 ETL、不做跨源 JOIN。
2. **ClickHouse 作为网关日志存储**：`cardo.gateway_logs` MergeTree，按天分区、30 天 TTL；本机容器限制 `--memory 1g`、`max_server_memory_usage=768MB` 与 2–4 个后台线程，并同步降低 MergeTree 预留阈值。控制面用只读 HTTP 查询，设置 `readonly=1`、超时、最大行数与查询内存上限。
3. **采样在 APISIX 日志阶段完成**：`cardo-auth-logger` 读取 `ngx.ctx.cardo_auth`，按 `(gateway, route, reason)` 首 N 条 + 比例采样 + 每 key 令牌桶抑制；始终保留 `redis_unavailable`/`idp_unavailable`/`internal_error`/`jwt_*` 与 5xx。事件带 `sample_rate`/`window_count`/`suppressed`，UI 明确标注 `coverage=sampled`；精确计数以 Prometheus 指标为准。
4. **指标走 Prometheus，不走日志**：APISIX 3.x prometheus export server 跨 worker 聚合；控制面每 60 秒抓取 managed 网关，只写 `gateway.metric_rollups` 分钟聚合（reason 计数为低基数 JSON），保留 90 天；不存 route/sub/client_id。
5. **内置平台告警**：`platform.observability_alerts` 保存拒绝率、Redis/IdP 不可用、刷新失败、熔断、未知 reason、漂移、网关离线、Agent 离线与证书关注；同一 `(kind, subject_type, subject_id)` 只保留一个未恢复事件；通知复用平台 SMTP/Webhook，告警只带聚合值并链接回审计过滤。
6. **自动漂移收敛是部署级 opt-in**：`AutoReconcileEnabled` 默认关闭，仅 managed 生效，冷却 1–1440 分钟；`DriftPollingService` 在漂移检测后调用 `ReconcileService`，成功/失败都写审计与指标。`ReconcileService` 必须用 `RuntimeBody()` 下发解析后的密钥，并将异常运行记录置为 failed，不能把未解析占位符发给数据面或留下 `running`。
7. **审计员是只读内置角色**：IdP 迁移种子 `platform-auditor`，拥有 `platform.read`、`audit.read`、`gateway.read`、`servers.read`、`apps.read`、`users.read`，不拥有任何写权限。

## 考虑过的替代方案

- **Loki 作为日志存储**：Grafana 生态更轻，但结构化过滤/聚合与 TTL 管理不如 ClickHouse；负责人确认 ClickHouse。
- **APISIX → OTel Collector/Vector → ClickHouse**：生产推荐，但本机多一层容器与配置；当前 `cardo-auth-logger` 直接批量写 ClickHouse HTTP，后续可在 SinkUrl 前插入 Collector，插件无需改动。
- **控制面 Postgres 存日志或审计仓库**：会把数据面体量压到控制面事务库，违反数据所有权；否决。
- **gateway Tab 用 Prometheus 查询语言**：只接受结构化过滤，避免把 PromQL 暴露给浏览器；指标另走 rollup 与概览。
- **自动收敛默认开启**：单节点 v1 不可控；改为默认关闭、明确 opt-in 与冷却，external 永不自动收敛。

## 后果

- 新增 `Cardo.Observability`、`platform.observability_alerts`、`gateway.metric_rollups`、网关部署自动收敛列与 `platform-auditor` 角色；`cardo-auth-logger` 成为系统插件，用户不可覆盖。
- 本机需要 `cardo-clickhouse` 容器与 APISIX 9091/9092 指标端口；`dev-up.ps1` 负责初始化建表与限制配置。
- 网关日志是采样数据，不能当作精确审计总量；需要精确计数时看 `gateway.metric_rollups` 或 APISIX Prometheus 指标。
- 自动收敛仍按目标发布 reconcile，不创建新发布、不改草稿；失败会保留漂移报告并触发告警。
