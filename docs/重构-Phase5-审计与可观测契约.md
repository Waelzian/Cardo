# Phase 5 审计与可观测契约

> 状态：2026-12-05 负责人确认实施。范围以[平台架构](平台架构.md)第 8、9 节为准；本文件是 Phase 5 的唯一实施契约。
> 前置：Phase 1（IdP 独立审计库与内部审计 API）、Phase 2（`cardo-auth` 热路径）、Phase 3（网关注册表与漂移）、Phase 4（Node/应用部署）。

## 1. 范围

Phase 5 交付四件事：

1. **安全审计中心**：Control Plane 侧联邦查询聚合器，三 Tab（运维与配置 / 身份与登录 / 网关日志），统一信封、每源独立游标、`coverage`、`retention_days` 与降级。
2. **网关日志管道**：`cardo-auth-logger` 在 APISIX 日志阶段采样/抑制/批量投递 ClickHouse；控制面只查询，不摄入、不写控制面 PostgreSQL。
3. **指标与告警**：APISIX prometheus export server + 网关低基数分钟 rollup + 控制面 `/metrics` + 内置平台告警；告警链接回审计过滤视图。
4. **自动漂移收敛**：Phase 3 遗留项；部署级开关，默认关闭，仅 `managed` 生效，带冷却时间与审计。

不在范围：多租户审计隔离、跨源 SQL JOIN、原始日志全文检索、告警规则表达式编辑器、日志存储 HA/集群、`GatewayDeployment` 改名（Phase 6）。

## 2. 模块与依赖

新增 `src/Cardo.Observability`，命名空间 `Cardo.Observability`：

```text
Cardo.Observability
  Contracts/            # 统一审计信封、观测概览、告警 DTO
  SecurityAudit/        # 联邦查询服务、端点、operations/gateway 适配器、IIdentityAuditSource
  GatewayLogs/          # ClickHouse 只读客户端与选项
  GatewayMetrics/       # 指标抓取、解析、分钟 rollup
  Alerts/               # 平台告警评估、存储、通知、端点
  Metrics/              # 控制面 /metrics 端点
```

依赖方向：`Cardo.Host → Cardo.Observability → Cardo.Platform → Cardo.Data → Cardo.Shared`。
`Cardo.Observability` 不引用 `Cardo.GatewayControl`/`Cardo.ServerControl`/`Cardo.Apps`；网关部署、证书、Agent 状态一律通过 `CardoDbContext` 只读。

身份审计适配器由 Host 实现：`Cardo.Host/PanelAuth/IdpAuditSource.cs` 实现 `IIdentityAuditSource`，用 `IdpProxyClient.SendServiceAsync` 调 IdP 内部 API；浏览器令牌不透传。

`Cardo.GatewayControl` 负责：日志插件配置编译、自动漂移收敛。`Cardo.Data` 新增实体与迁移。

## 3. 数据所有权

| 表 | 写入方 | 读取方 | 说明 |
|---|---|---|---|
| `platform.observability_alerts` | EF（Observability 告警服务） | EF | 内置平台告警事件；同一 `(kind, subject_type, subject_id)` 同时最多一个未恢复事件 |
| `gateway.metric_rollups` | Dapper（Observability 指标采集） | Dapper/EF 只读 | 每部署每分钟低基数聚合；保留 90 天；不存原始日志 |
| `control.gateway_deployments` 新列 | EF（GatewayControl） | EF | `auto_reconcile_enabled`、`auto_reconcile_cooldown_minutes`、`last_auto_reconcile_at` |

网关日志只存 ClickHouse `cardo.gateway_logs`，控制面 PostgreSQL 不建日志表。

## 4. 联邦审计 API

### 4.1 端点

```text
GET /api/security-audit/sources
GET /api/security-audit/{source}
```

`source` ∈ `operations | identity | gateway`。三个 Tab 独立查询、独立游标，不共享分页。

公共查询参数：

```text
from, to, cursor, limit
action, actor_id, result, category
gateway_id, route_id, request_id
status, reason          # 仅 gateway
```

- `from`/`to`：RFC3339；缺省 `to=now`、`from=to-24h`；单次最大 31 天。
- `limit`：默认 50，最大 200。
- 非法参数返回 400；源不可用返回 503，响应体带 `code` 与 `message`。

统一响应：

```json
{
  "source": "operations",
  "schema_version": 1,
  "items": [
    {
      "id": "123",
      "occurred_at": "2026-12-05T12:00:00Z",
      "source": "control-plane",
      "category": "change",
      "actor": { "type": "user", "id": "...", "name": "..." },
      "action": "gateway.release.published",
      "target": { "type": "deployment", "id": "..." },
      "result": "success",
      "correlation_id": "...",
      "coverage": "complete",
      "details": {}
    }
  ],
  "next_cursor": null,
  "has_more": false,
  "coverage": "complete",
  "retention_days": 365,
  "warnings": []
}
```

`/sources` 返回每个源的可用性与保留策略：

```json
{
  "items": [
    { "source": "operations", "available": true, "coverage": "complete", "retention_days": 365, "error": null },
    { "source": "identity", "available": true, "coverage": "complete", "retention_days": 365, "error": null },
    { "source": "gateway", "available": false, "coverage": "sampled", "retention_days": 30, "error": "log_store_unavailable" }
  ]
}
```

### 4.2 适配器

- **operations**：`platform.audit_events`，EF 只读；`category` 映射：`panel.login.*`/`break_glass.*` → `login`，`panel.sensitive.*` → `auth`，其余 `change`；`coverage=complete`。
- **identity**：Host → `GET {Idp:Issuer}/api/internal/audit/logs`，服务令牌；原样透传 IdP 游标与 `coverage`；IdP 不可用只影响该源。
- **gateway**：ClickHouse `cardo.gateway_logs` 只读查询；只接受结构化过滤，不接受原始 SQL/LogQL；强制时间范围、最大行数、查询超时；`coverage=sampled`。

### 4.3 查询审计

每次三 Tab 查询（含 `/sources`）写一条控制面审计：

```text
action: security_audit.queried
result: success | failure
target_type: audit_source
target_id: operations | identity | gateway
detail: {"filters": {...}, "returned": 50, "duration_ms": 12}
```

不记录查询结果与敏感明细。查询审计本身写入 `platform.audit_events`。

### 4.4 权限

- 统一 `audit.read`。
- 新增内置角色 `platform-auditor`：`platform.read`、`audit.read`、`gateway.read`、`servers.read`、`apps.read`、`users.read`（只读）；由 IdP 迁移种子创建。
- 导出：`GET /api/security-audit/{source}/export`，`audit.read`，CSV；单次最多 10,000 行，超过返回 400 `export_too_large`，提示缩小时间范围；不引入异步任务表。

## 5. 网关日志管道

### 5.1 `cardo-auth-logger` 插件

新增 `deploy/apisix/plugins/cardo-auth-logger.lua`，APISIX `log` 阶段：

- 输入：
  - `ngx.ctx.cardo_auth`：`cardo-auth`/key-auth/native 事件标签；缺失时生成通用访问事件。
  - `ngx.var.status`、`ngx.var.uri`、`ngx.var.request_method`、`ngx.var.request_id`。
- 采样：
  - `always_reasons`：`redis_unavailable`、`idp_unavailable`、`internal_error`、`jwt_unavailable`、`jwt_expired`，以及 `status >= 500`；100% 保留。
  - 按 `reason` 配置基础采样率：`missing_token`/`invalid_token` 1%，`insufficient_scope`/`method_not_allowed`/`revoked` 10%，`ok`（放行）1%。
  - 每 `(gateway, route, reason)` 每 `window_seconds` 保留前 `first_n` 条；其余按采样率。
  - 每 key 令牌桶 `bucket_per_second`；超限只累加 `suppressed`，不阻塞请求。
- 事件字段：

```json
{
  "id": "uuid",
  "occurred_at": "2026-12-05T12:00:00.123Z",
  "gateway_id": "gw-prod-1",
  "route_id": "r-123",
  "event_type": "auth.denied",
  "plane": "cardo",
  "result": "deny",
  "reason": "insufficient_scope",
  "status": 403,
  "method": "POST",
  "path": "/api/orders",
  "client_id": "app-orders",
  "subject": "user-uuid",
  "token_hash_prefix": "a1b2c3d4",
  "refresh": "hit",
  "latency_ms": 3,
  "sample_rate": 0.1,
  "window_count": 1234,
  "suppressed": 1222,
  "request_id": "...",
  "coverage": "sampled",
  "details": {}
}
```

不记录 opaque token、内部 JWT、Authorization 头、Cookie、完整 IP。

> 例外（2026-12-05）：实时大屏的 24 小时流表 `cardo.gateway_access_stream` 记录 real-ip 后的客户端地址，用于 Geo 飞线与单 IP 拉黑；不导出、不写长期审计。见 [ADR-0050](adr/0050-realtime-traffic-map.md)。

- 投递：每 worker 内存缓冲，`batch_size` 或 `flush_interval_ms` 触发；`resty.http` 以 `JSONEachRow` 批量 POST ClickHouse；失败丢弃并累加 `cardo_auth_log_dropped_total{gateway}`；缓冲上限 `max_buffer`，超出丢弃最旧批次并计数。
- 指标：`cardo_auth_suppressed_total{gateway,reason}`、`cardo_auth_log_dropped_total{gateway}` 注册到 APISIX prometheus registry。
- 插件配置由编译期注入，用户不可在路由/全局插件中覆盖；未配置 `Gateway:LogPipeline:Enabled` 时不注入。

### 5.2 ClickHouse

- 容器 `cardo-clickhouse`（`clickhouse/clickhouse-server:24.8`），`--memory 1g --cpus 1.0`。
- `deploy/clickhouse/limits.xml`：`max_server_memory_usage=768MB`、`max_concurrent_queries=16`、后台池各 2–4 线程、`max_thread_pool_size=1000`；同步降低 MergeTree 预留阈值（后台池只有 4 线程），关闭 `query_log`/`query_thread_log`/`trace_log`/`metric_log`/`asynchronous_metric_log` 降低后台写。
- `deploy/clickhouse/init.sql`：数据库 `cardo`，表 `cardo.gateway_logs`：

```sql
ENGINE = MergeTree
PARTITION BY toDate(occurred_at)
ORDER BY (gateway_id, occurred_at, id)
TTL toDateTime(occurred_at) + INTERVAL 30 DAY
```

- 本机端口：HTTP `127.0.0.1:18123`，native `127.0.0.1:19000`；APISIX 通过容器网络 `clickhouse:8123` 写入。
- 控制面查询账号只读；查询设置 `readonly=1`、`max_execution_time`、`max_result_rows`。

### 5.3 编译注入

`PluginCompiler.BuildRoutePlugins` 在用户插件校验后，对 HTTP 路由注入 `cardo-auth-logger`；配置来自 `Gateway:LogPipeline`，ClickHouse 口令以 `CompiledSecret` 进入快照密文。stream 路由 v1 不注入（L4 仍可用 `syslog`），文档注明。

## 6. 指标

### 6.1 APISIX

`deploy/apisix/config.yaml` 与 `config-b.yaml` 启用：

```yaml
plugin_attr:
  prometheus:
    export_addr:
      ip: 0.0.0.0
      port: 9091
```

- 本机 A 发布 `127.0.0.1:9091`，B 发布 `127.0.0.1:9092` 到容器 `9091`。
- 使用 APISIX 3.x prometheus export server（跨 worker 聚合），不逐 worker 抓取。

### 6.2 网关 rollup

`GatewayMetricCollector` 每 60 秒抓取 `managed` 部署的 `http://<admin-host>:9091/apisix/prometheus/metrics`，解析 `apisix_cardo_auth_*`，按部署写 `gateway.metric_rollups` 分钟桶：

```text
deployment_id, bucket_at
requests, allowed, denied
redis_unavailable, idp_unavailable
refresh_ok, refresh_fail, refresh_locked
breaker_open, mapping_write_failed
reason_counts jsonb
scrape_ok, error
```

- 只存聚合值，不存 `route`/`sub`/`client_id` 等高基数字段。
- 计数器重置（APISIX 重启）按当前值作为增量。
- 保留 90 天；过期由采集器每日清理。

### 6.3 控制面 `/metrics`

`GET /metrics`（无鉴权，Host 默认仅回环）输出低基数文本：

```text
cardo_security_audit_queries_total{source,result}
cardo_gateway_log_queries_total{result}
cardo_gateway_metric_scrapes_total{result}
cardo_platform_alerts_open{severity}
cardo_gateway_auto_reconciles_total{result}
```

标签值固定枚举，不使用 `sub`、`client_id`、`request_id`。

## 7. 告警

### 7.1 内置规则

| kind | 条件 | 严重级 |
|---|---|---|
| `gateway_deny_rate` | 5 分钟请求数 ≥ 50 且拒绝率 ≥ 50% | warning |
| `gateway_redis_unavailable` | 5 分钟内 `redis_unavailable` ≥ 5 | critical |
| `gateway_idp_unavailable` | 5 分钟内 `idp_unavailable` ≥ 5 | critical |
| `gateway_refresh_failure` | 5 分钟内 `refresh_fail` ≥ 10 | warning |
| `gateway_breaker_open` | 5 分钟内 `breaker_open` > 0 | warning |
| `gateway_unknown_reason` | 出现白名单外 `reason` | warning |
| `gateway_drift_open` | 漂移报告 open 超过 10 分钟 | warning |
| `gateway_offline` | `last_health_status != healthy` 持续 3 分钟 | critical |
| `agent_offline` | 活跃节点 Agent 超过 `Server:Agents:OfflineAfterSeconds` 未见 | warning |
| `certificate_expiring` | 证书 `expiring` / `renewal_failed` / `expired` | warning / critical |

### 7.2 事件与通知

- `platform.observability_alerts` 状态 `firing | resolved`；恢复时写终态，不删除历史。
- 通知渠道：平台 SMTP（收件人取平台设置新增的告警收件人）与平台 Webhook；同一事件再次提醒间隔 60 分钟。
- 告警事件带 `detail.query`（来源 + 过滤条件），UI 一键跳到安全审计中心过滤视图。
- 告警不摄入原始日志，只带聚合值与计数。

### 7.3 端点

```text
GET /api/observability/overview
GET /api/observability/alerts?state=&kind=&severity=&page=&pageSize=
GET /api/observability/gateways
GET /api/observability/gateways/{id}/series?hours=24
```

权限：`platform.read`；`/metrics` 无鉴权。

## 8. 自动漂移收敛

- `GatewayDeployment` 新增：
  - `AutoReconcileEnabled`（默认 `false`）
  - `AutoReconcileCooldownMinutes`（默认 10，范围 1–1440）
  - `LastAutoReconcileAt`
- 仅 `managed` 可开启；`external` 开启返回 409 `capability_not_supported`。
- `DriftPollingService` 每轮漂移检测后：
  - 存在 open 漂移、无进行中发布、无活跃租约、冷却已过 → 调用 `ReconcileService.ReconcileAsync`（系统操作者）。
  - 成功写审计 `gateway.deployment.auto_reconciled`，detail 含 `run_id`、`drift_report_id`；失败写 `gateway.deployment.auto_reconcile_failed`，detail 含错误摘要。
  - 更新 `LastAutoReconcileAt`。
- 手动 reconcile 语义不变；自动收敛不创建新发布、不改草稿。
- 界面：部署编辑增加“自动收敛漂移”开关与冷却分钟；仅 managed 显示。

## 9. 配置项

| 键 | 默认 | 说明 |
|---|---|---|
| `Observability:LogStore:Enabled` | `true` | 网关日志源可用性 |
| `Observability:LogStore:Url` | `http://127.0.0.1:18123` | 控制面查询 ClickHouse HTTP |
| `Observability:LogStore:Username/Password` | `cardo` / 空 | 只读账号；口令由环境变量注入 |
| `Observability:LogStore:RetentionDays` | `30` | 与 ClickHouse TTL 一致 |
| `Observability:Metrics:Enabled` | `true` | 网关指标采集 |
| `Observability:Metrics:Port` | `9091` | APISIX export server 端口 |
| `Observability:Metrics:IntervalSeconds` | `60` | 采集间隔 |
| `Observability:Alerts:Enabled` | `true` | 平台告警 |
| `Gateway:LogPipeline:Enabled` | `true` | 是否向路由注入日志插件 |
| `Gateway:LogPipeline:SinkUrl` | `http://clickhouse:8123` | APISIX 侧 ClickHouse 地址 |
| `Gateway:LogPipeline:Username/Password` | `cardo` / 空 | 写入账号；口令进入快照密文 |
| `Gateway:LogPipeline:SampleAllow` | `0.01` | 放行采样率 |
| `Gateway:LogPipeline:FirstNPerWindow` | `3` | 每 key 首 N 条 |
| `Gateway:LogPipeline:BatchSize` | `100` | 批量条数 |
| `Gateway:LogPipeline:FlushIntervalMs` | `2000` | 批量间隔 |

## 10. 界面

- `/security-audit`：三 Tab；顶部时间范围（1h/24h/7d/30d/自定义）、来源、操作者、动作、结果、网关、路由、`request_id`、`reason`；表格带 `coverage` 徽标；详情抽屉展示统一事件与原始 `details` JSON；按源 CSV 导出；源不可用时该 Tab 显示降级说明，其他 Tab 正常。
- `/gateway/observability`：网关健康与能力（`metrics_read`/`log_read`）、请求/拒绝率、Redis/IdP 错误、刷新失败、24h 趋势、告警列表与自动收敛开关；告警链接到审计过滤视图。
- 导航：新增「安全审计」分组与「网关观测」入口。
- 设计流程：按 `AGENTS.md` 第 9 节先调用 `impeccable`，沿用「聚焦操作」；Phase 6 再按新 IA 迁移。

## 11. 验收

`tools/refactor-phase5-accept.ps1`：

1. 启动 PostgreSQL/Redis/etcd/APISIX/ClickHouse（或复用），Host/IdP 运行；确认 migration 与种子角色。
2. 创建环境/网关/应用/路由，发布；生成控制面、身份、网关三类事件。
3. 三源查询：统一信封、游标、过滤、`coverage`、`retention_days`；`/sources` 可用性；查询审计落库。
4. 网关日志：制造 `missing_token`/`invalid_token`/`insufficient_scope`；等待 ClickHouse；断言 `coverage=sampled`、`sample_rate`、`suppressed`、`request_id` 过滤；断言控制面 PostgreSQL 无日志表。
5. ClickHouse 降级：停止容器，gateway Tab 返回 503 且 operations/identity 正常；恢复。
6. 指标：APISIX 9091 暴露 `apisix_cardo_auth_requests_total`；Host `/metrics` 暴露控制面指标；`gateway.metric_rollups` 有分钟桶。
7. 告警：制造拒绝率突增/Redis 不可用，断言 firing、通知记录、恢复后 resolved；证书到期与 Agent 离线按现有数据构造。
8. 自动收敛：直接改 APISIX 托管资源制造漂移；开启自动收敛；断言恢复、`last_auto_reconcile_at` 更新、审计事件；冷却期内不重复。
9. 权限：viewer 无 `audit.read` 返回 403；`platform-auditor` 只读可查三源。

## 12. 已确认决策与遗留

2026-12-05 负责人确认：

1. 网关日志存储使用 ClickHouse，限制内存上限与后台线程数。
2. 自动漂移收敛纳入 Phase 5，部署级开关默认关闭。

遗留到 Phase 6：`GatewayDeployment` → `Gateway` 改名、IA 统一、旧页面清理、全量视觉迁移。

## 13. 实施记录（2026-12-05）

- 模块：`Cardo.Observability`（Contracts/SecurityAudit/GatewayLogs/GatewayMetrics/Alerts/Observability/Infrastructure），Host 通过 `AddObservability` 与 `MapObservabilityEndpoints` 装配；`IdpAuditSource` 在 Host `PanelAuth` 中用服务令牌调用 IdP。
- 数据：迁移 `Phase5Observability` 新增 `platform.observability_alerts`、`gateway.metric_rollups` 与 `control.gateway_deployments` 自动收敛列；IdP 迁移 `Phase5AuditorRole` 种子 `platform-auditor`。
- 网关日志：`deploy/apisix/plugins/cardo-auth-logger.lua` 由编译期注入 HTTP 路由；`cardo-auth-logger` 加入 APISIX 插件清单；`dev-up.ps1` 增加 `cardo-clickhouse`、`/etc/clickhouse-server/config.d/limits.xml`、`docker-entrypoint-initdb.d/init.sql` 与 APISIX 9091/9092 指标端口。
- 指标：APISIX prometheus export server 跨 worker 聚合；`GatewayMetricCollector` 每 60 秒写分钟 rollup；控制面 `/metrics` 暴露低基数指标。
- 告警：`PlatformAlertEvaluator` 评估拒绝率、Redis/IdP 不可用、刷新失败、熔断、未知 reason、漂移、网关离线、Agent 离线与证书关注；`PlatformAlertNotifier` 复用平台 SMTP/Webhook。
- 自动收敛：`DriftPollingService` 第二轮 `AutoReconcileAsync`，冷却与审计；`ReconcileService` 修正为使用 `RuntimeBody()` 下发、异常时将运行记录置为 failed，避免把未解析占位符发给数据面或留下 running 记录。
- 验收：`tools/refactor-phase5-accept.ps1` 本机通过（三源查询、查询审计、网关日志采样、CSV 导出、ClickHouse 降级、指标 rollup、告警触发/恢复、自动收敛、内置角色）。
