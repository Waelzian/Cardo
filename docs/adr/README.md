# 架构决策记录索引

> 本目录一份 ADR 只记录一个决策，状态以文件开头为准；被取代/修订的 ADR 保留原文，不删除。新决策按顺序编号追加，并在本索引登记。
> 现行方案与 ADR 冲突时，以日期更晚的 ADR 或现行方案为准；历史过程见 git 历史。

## IdP 核心（保留）

| ADR | 决策 | 状态 |
|---|---|---|
| [0001](0001-identity-claims-in-internal-jwt.md) | 内部令牌按资源可选携带身份声明 | accepted（前提：网关换票架构） |
| [0002](0002-maintain-phantom-token.md) | 维持网关换票架构（Phantom Token） | accepted |
| [0004](0004-session-lifetime-and-step-up.md) | 会话空闲/绝对双上限与敏感操作再认证 | accepted |

## 平台重构（2026-12-04）

| ADR | 决策 | 状态 |
|---|---|---|
| [0045](0045-infrastructure-platform-and-three-plane-architecture.md) | 基础设施纳管平台、Node/App Store、Control Plane / IdP / APISIX 三运行时边界、Redis 令牌映射、Gateway Registry、联邦审计 | accepted；目标架构见[平台架构](../平台架构.md) |
| [0046](0046-cardo-auth-redis-first-with-idp-resolve-fallback.md) | `cardo-auth` Redis 优先、IdP resolve 兜底/续签、Redis 故障熔断限流；标准 introspection 与网关 resolve 分离 | accepted；契约见[Phase 2 令牌热路径](../重构-Phase2-网关令牌热路径契约.md) |
| [0047](0047-gateway-registry-kind-and-capability-policy.md) | 网关注册表用 `managed`/`external` 类型 + 能力策略；External 只报告漂移、禁止插件/代理、注销仅移除注册 | accepted；契约见[Phase 3 网关注册表](../重构-Phase3-网关注册表契约.md) |
| [0048](0048-app-store-package-and-container-deployment.md) | 应用包用 Cardo manifest；Agent 走 Docker Engine API；单节点/共享网络/命名卷；系统应用双人审批 | accepted；契约见[Phase 4](../重构-Phase4-Node与应用商店契约.md) |
| [0049](0049-audit-federation-and-gateway-log-pipeline.md) | 控制面联邦审计三源；ClickHouse 网关日志 + APISIX 采样；Prometheus 低基数 rollup；内置平台告警；自动漂移收敛 opt-in | accepted；契约见[Phase 5](../重构-Phase5-审计与可观测契约.md) |
| [0050](0050-realtime-traffic-map.md) | 实时大屏：24h `gateway_access_stream`、边缘分层采样、按需 1s SSE 聚合、GeoLite2 + ip2region 双引擎、24h IP 例外、拉黑保存后发布 | accepted；见[任务书](../cardo实时请求大屏.md) |
| [0051](0051-certificate-center-and-gateway-tls-binding.md) | 证书中心独立为 `Cardo.Certificates`；网关只保留 TLS 绑定与推送适配器；证书状态与绑定推送状态分离 | accepted；契约见[证书中心与网关绑定](../证书中心与网关绑定契约.md) |
| [0052](0052-server-telemetry-clickhouse-ingest.md) | 10k 节点目标：服务器遥测原样与 1min rollup 迁 ClickHouse，批量摄取 + 背压，80 GiB 容量守卫，告警按指标批量查询；PostgreSQL 只留台账与心跳 | accepted（2026-12-07）；方案见[服务器遥测 ClickHouse 迁移方案](../服务器遥测-ClickHouse迁移方案.md) |

## 产品、基线与进程拓扑

| ADR | 决策 | 状态 |
|---|---|---|
| [0011](0011-control-panel-as-product.md) | 控制面板是产品，IdP/网关/服务器是模块 | superseded by [0045](0045-infrastructure-platform-and-three-plane-architecture.md) |
| [0012](0012-apisix-data-plane.md) | 网关数据面采用 APISIX 标准模式 | accepted；插件白名单由 0027 取代，对象映射见 0026，原生边界见 0034 |
| [0013](0013-server-agent-reverse-tunnel.md) | 服务器代理采用反向隧道、会话录制与分阶段主机管理 | accepted |
| [0014](0014-observability-postgres-rollup.md) | 可观测性用 Postgres 汇总 + Prometheus/OTel 端点 | accepted |
| [0015](0015-apisix-publish-reconciliation.md) | APISIX 发布采用资源级 apply、对账与补偿回滚 | accepted |
| [0016](0016-keep-oidc-core-refactor-tokens.md) | 保留 OIDC 协议核心，重构令牌表示与身份链路 | accepted |
| [0017](0017-new-schema-and-frontend-baseline.md) | 新数据 schema 与新前端信息架构 | accepted |
| [0018](0018-identity-edge-forward-auth.md) | 薄 .NET 身份服务 + APISIX forward-auth | superseded by [0045](0045-infrastructure-platform-and-three-plane-architecture.md)（热路径改 `cardo-auth` + Redis） |
| [0019](0019-server-agent-go.md) | 服务器代理使用 Go | accepted |
| [0020](0020-m0-baseline-migration.md) | M0 改名、单初始迁移、IdP 数据迁移与本地 APISIX 环境 | accepted |

## 网关模型与发布

| ADR | 决策 | 状态 |
|---|---|---|
| [0021](0021-identity-edge-route-policy-read-model.md) | 身份边缘读取最小路由策略读模型 | superseded by [0045](0045-infrastructure-platform-and-three-plane-architecture.md)（RoutePolicy 编译进路由配置） |
| [0022](0022-per-deployment-gateway-config.md) | 网关配置以部署为单位，克隆复用 | accepted |
| [0023](0023-business-model-resource-and-scope-ownership.md) | 业务应用持有授权资源，路由持有 Scope 与方法约束 | accepted |
| [0024](0024-curated-plugin-catalog.md) | 插件目录采用受控类型化表单 | superseded by 0027 |
| [0025](0025-async-release-and-per-deployment-compensation.md) | 发布异步执行，以运行时为 diff 基准并补偿失败步骤 | accepted |
| [0026](0026-gateway-objects-map-to-apisix-resources.md) | 网关业务对象与 APISIX 资源一一映射 | accepted；`service/plugin_config/原始 JSON` 边界由 0034 修订 |
| [0027](0027-plugin-catalog-schema-driven.md) | 插件目录改为部署探测、schema 驱动与拒绝清单 | accepted；元数据由 0031、身份模式由 0032、插件包由 0033 修订 |
| [0028](0028-api-key-consumers.md) | API Key 消费者作为第三种保护类型 | accepted |
| [0029](0029-l4-stream-routes.md) | L4 流路由作为第二种路由类型，只允许无身份保护 | accepted；TLS 边界由 0039 修订 |
| [0030](0030-identity-edge-trust-boundary.md) | 身份边缘补信任边界并审计鉴权决策 | superseded by [0045](0045-infrastructure-platform-and-three-plane-architecture.md)（IdentityEdge 退出热路径） |

## 网关通用化、APISIX 管理与 UI

| ADR | 决策 | 状态 |
|---|---|---|
| [0031](0031-manage-plugin-metadata.md) | 托管 APISIX `plugin_metadata` | accepted |
| [0032](0032-gateway-identity-modes.md) | 网关身份模式 `cardo`/`native`/`hybrid` 与插件策略 | accepted |
| [0033](0033-plugin-packages-and-panel-installation.md) | 插件包与面板安装（签名、审批、代理、执行器） | accepted |
| [0034](0034-native-resources-and-field-patches.md) | 原生字段补丁与原生资源（受控高级模式） | accepted；Phase 3 已实施 |
| [0035](0035-capability-profile-and-data-plane-adapter.md) | 能力档案与 `IGatewayDataPlane` 适配器 | accepted |
| [0036](0036-declarative-export.md) | 声明式只做导出/导入，Admin API 仍是主路径 | accepted |
| [0037](0037-full-ui-refactor-and-visual-reset.md) | 全站 UI 重构与视觉方向重置（「聚焦操作」） | accepted；U1–U5 已实施 |
| [0038](0038-gateway-agent-protocol.md) | 网关代理协议与安装执行器（HTTPS/JSON + mTLS） | accepted |
| [0039](0039-stream-listener-profile.md) | 四层监听档案与下游客户端 CA | accepted |
| [0040](0040-auth-planes-and-native-credentials.md) | 认证平面（Cardo/Native/None）与原生消费者凭据 | accepted |

## M3 服务器与 MFA

| ADR | 决策 | 状态 |
|---|---|---|
| [0041](0041-m3-server-control-unified-contract.md) | M3 服务器控制面统一契约、8 项规范与里程碑拆分 | accepted |
| [0042](0042-agent-bulk-transport-and-flow-control.md) | Agent bulk 传输、二进制分帧与信用流控 | accepted |
| [0043](0043-mfa-policy-matrix-and-token-recheck.md) | MFA 策略矩阵、令牌路径复核与自锁防护 | accepted |
| [0044](0044-windows-server-agent.md) | Windows 服务器 Agent 正式支持 | accepted |

## 阅读提示

- 只看当前结论：先读[平台架构](../平台架构.md)与上表中状态为 accepted 且未被修订/取代的最近 ADR；旧控制面板定位与 `forward-auth` 链路已由 0045 替代。
- 查为什么这样设计：按编号读 ADR 的“背景/决定/考虑过的替代方案/后果”。
- 查实施结果与遗留：读代码与现行方案；已删除的 M2.7 归档见 git 历史。
