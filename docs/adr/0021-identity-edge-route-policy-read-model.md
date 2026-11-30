# 身份边缘读取最小路由策略读模型

> 状态：accepted（2026-11-21）。M1 实施。2026-11-22 M2.5 修订：`required_scopes` 改为方法级映射；`api_key` 行只记录保护类型；L4 路由不写入。

## 背景

ADR-0018 规定 APISIX 对 `bearer` 路由调用 IdentityEdge，并把 `$route_id` 通过 `forward-auth.extra_headers` 传给身份服务；身份服务按路由 ID 取得该路由的资源、必需 Scope 与保护类型。M1 需要这条链路可运行，但 M2 的业务应用/路由模型尚未建立。

## 决定

新增 `gateway.route_policies` 作为**最小读模型**：

- 列：`route_id`（APISIX 路由 ID）、`protection`（`bearer/session/anonymous/api_key`）、`resource_identifier`、`method_scopes`（HTTP 方法到 Scope 列表的映射）、`enabled`、`updated_at`。
- 写入方：`Cardo.GatewayControl`。M1 提供 `/api/control/route-policies/{routeId}` 运维登记接口；M2 的网关编译/发布写入同一张表，M2.5 起该接口只允许非受管路由并强制审计。
- 读取方：`Cardo.IdentityEdge` 直接只读该表，按 `route_id` 查询并缓存（M2.5 起默认 10 秒且不超过内部 JWT 寿命）；未知、停用、非 `bearer` 或缺少资源标识的路由一律拒绝（fail-closed）。`api_key` 行只记录保护类型，不参与边缘鉴权；L4 路由不写入本表。
- 该表不是 M2 的业务路由模型；业务应用、路由、上游、编译、发布与对账仍按 M2 设计落地。

## 考虑过的替代方案

- **IdentityEdge 通过 HTTP 向控制面板取策略**：避免读 `gateway` schema，但数据面在控制面板不可用时会 fail-closed，且需要额外的内部鉴权与重试；M1 不采用。
- **IdentityEdge 读本地配置文件**：最快，但会成为 M2 必须替换的占位实现，违反“完整交付、不留占位”。
- **从 APISIX Admin API 读路由 labels**：把 Admin key 暴露给数据面，且 APISIX 路由配置不是权威来源；否决。
- **把 M1 的身份边缘推迟到 M2**：M1 的验收（opaque → 内部 JWT、401/403、撤销）无法完成；否决。

## 约束与后果

- 身份边缘只读，不写 `gateway` schema；写入仍归 GatewayControl。
- 路由策略缓存 TTL 默认 10 秒，且不得超过内部 JWT 寿命；策略变更通过短 TTL 收敛，部署下线会先停用策略。
- 边缘进程与 Host 共用 PostgreSQL 与 Data Protection 密钥环；本地用只读 bind mount 共享密钥环，生产用部署密钥库。
- `X-Cardo-Route-Id` 只信任 APISIX 注入；边缘仅监听内网/容器网络，并通过共享密钥校验请求来源（ADR-0030）。客户端伪造的 `X-Cardo-Route-Id` 不得进入上游（APISIX `proxy-rewrite` 移除）。
- 身份边缘至少双实例、active-active；策略缓存是进程内的，允许短时不一致，鉴权结果仍以数据库中的令牌/会话状态为准。
