# 基础设施纳管平台与三运行时边界

> 状态：accepted（2026-12-04）。取代 [ADR-0011](0011-control-panel-as-product.md) 的产品定位；[ADR-0018](0018-identity-edge-forward-auth.md)、[ADR-0021](0021-identity-edge-route-policy-read-model.md)、[ADR-0030](0030-identity-edge-trust-boundary.md) 的 `forward-auth`/IdentityEdge 热路径决策由本 ADR 替代，保留为历史。

## 背景

2026-11-21 的定位是“控制面板是产品，IdP/网关/服务器是模块”。实际代码重心已经偏向网关（`GatewayControl` 约 4 万行），控制面板本身只剩概览与审计；网关又已支持 `native`/`hybrid`、插件包、原生资源与外部 IdP。定位叙事与代码事实脱节。

新的产品方向是**基础设施纳管平台**：任意 Linux/Windows 机器安装 `cardo-agent` 后成为算力池中的 Node；平台通过应用商店在节点上部署 Redis、MySQL、APISIX、Cardo IdP 等组件。网关与 IdP 从“平台的固定模块”变为“平台上的第一方应用 / 独立运行时”。

同时，鉴权热路径需要去掉每请求的 .NET 边缘服务与数据库查询：IdP 把 opaque → 内部 JWT 映射写入 Redis，APISIX 用 `cardo-auth` Lua 插件读取并注入内部 JWT。

## 决定

1. **产品定位**：Cardo 是单组织内部的基础设施纳管平台。核心资产是 Node 池 + App Store；应用包定义能力，平台不硬编码 Redis/MySQL/APISIX/IdP。
2. **三个运行时边界**：Cardo Control Plane（管理面）、Cardo IdP（.NET 认证中心）、APISIX Gateway（数据面）。Control Plane 不在业务流量路径上。
3. **IdP 独立**：IdP 从 Host 拆出，自有 PostgreSQL 库；用户、角色、客户端、会话、签名密钥归 IdP。Control Plane 通过 OIDC/OAuth2、管理 API、审计 API 与 IdP 交互，不直读 IdP 库。
4. **令牌链路**：IdP 颁发 opaque token 与内部 JWT，并把 `hash(opaque) → 内部 JWT + claims` 写入 Redis。Key TTL 锚定 opaque 到期，内部 JWT 字段短 TTL（默认 60 秒）；刷新采用单飞锁、双重检查、抖动与墓碑，防止缓存击穿/惊群和撤销令牌复活。
5. **`cardo-auth`**：APISIX 第一方 Lua 插件，负责 Redis 查询、临近过期时回源 IdP 刷新、RoutePolicy 校验、注入内部 JWT、剥离原始 Authorization。只写请求上下文与有界内存计数，不写文件、不发日志网络。`forward-auth` 与 IdentityEdge 退出热路径。
6. **Gateway Registry**：Control Plane 统一注册所有网关；`managed` 与 `external` 共用数据模型与查询面，但通过能力位严格分层：Managed 负责 APISIX 生命周期、插件、证书、漂移；External 只配置、探测、报告，运营方负责生命周期。
7. **认证平面**：保留 `bearer` / `api_key` / `native` / `anonymous`。`bearer` 走 `cardo-auth`；`api_key` 仍走 APISIX `key-auth`；`native` 是外部 IdP/原生插件的逃生口；`session` 第一版不交付。`identityMode` 按网关实例配置。
8. **审计**：Control Plane 的【安全审计中心】是联邦查询聚合器，不是中央仓库。运维/配置审计查 Control Plane 库；身份/登录审计调用 IdP `/api/internal/audit/logs`；网关拒绝日志查可观测存储。Control Plane 不做 ETL、不做跨源 JOIN、不把数据面海量日志写入控制面库。
9. **数据面日志**：`cardo-auth` 只做结构化打标；采样、聚合、限流、外发由独立 logger/APISIX 日志阶段完成；精确计数以指标为准，日志只保留可调查样本。
10. **App Store v1 边界（默认）**：单节点部署、手动/标签放置、host 端口、本地卷、无 overlay/分布式存储；有状态应用按单节点 + 备份；Windows Node 支持 Windows 容器，Linux 应用只调度到 Linux Node；第一套 IdP 由安装器部署，不由 App Store 自举。

## 考虑过的替代方案

- **继续保留 IdentityEdge + `forward-auth`**：实现成熟，但每请求多一次 .NET 调用与数据库查询，且 IdP 与网关共享库。否决。
- **`openid-connect` introspection 直连 IdP**：每请求一次 IdP HTTP 调用，延迟与可用性更差。否决。
- **`cardo-auth` 在网关本地签发 JWT**：需要把签名私钥下发到 APISIX，扩大密钥暴露面。否决；由 IdP 预签名、Redis 只读。
- **把 IdP 审计与网关日志都写进 Control Plane 库**：破坏数据所有权，数据面洪峰直接冲垮控制面数据库。否决。
- **用 Kubernetes/Nomad 作为第一版编排核心**：能力过剩、运维复杂、Windows 容器边界不清。第一版自研薄编排，复用 Docker 原语；后续按规模再评估。

## 后果

- 模块与命名调整：`ServerControl` → Nodes；`GatewayControl` → Gateway；`ControlPanel` → Control Plane 的读模型/审计；`IdentityEdge` 退出热路径。
- 新增核心子系统：App Store/部署编排器、Node 模型、Gateway Registry、`cardo-auth` 插件、Redis 令牌映射、联邦审计中心、日志管道。
- Redis 成为 Tier-0 依赖：需 Sentinel/Cluster、TLS、ACL、`noeviction`、持久化；故障时鉴权 fail-closed。
- `cardo-auth` 成为第一方 APISIX 插件：需要签名分发、版本兼容矩阵、Managed/External 安装校验。
- Control Plane 多实例需要 PostgreSQL 租约/领导者选举；没有租约前不得声称 active-passive 已实现。
- 旧文档与 ADR 保留为历史；新重构以 [平台架构](../平台架构.md) 为唯一目标架构基线。
