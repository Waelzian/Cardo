# 身份链路采用薄 .NET 身份服务 + APISIX forward-auth

> 状态：accepted（2026-11-21）。
>
> 2026-11-27 修订：`forward-auth` 仅在 `cardo` 模式生成；`native`/`hybrid` 模式可按部署选择，见 [ADR-0032](0032-gateway-identity-modes.md)。

APISIX 没有官方 Phantom Token 插件；`openid-connect` 只能 introspect 或转发原 token，不能签发内部 JWT。`forward-auth` 可以在每个 `bearer` 请求调用外部服务，并通过 `upstream_headers` 把响应头写入上游；APISIX 3.17 起会移除客户端自带的同名 `Authorization` 头。

决定：APISIX 对 `bearer` 路由启用 `forward-auth`，调用一个**薄 .NET 身份服务**。该服务不代理流量，只校验 opaque token、资源/Scope/会话/客户端与撤销状态，成功后返回 `Authorization: Bearer <内部 JWT>`；APISIX 通过 `upstream_headers` 转发该头，并确保客户端原始 Authorization 不进入上游。APISIX 固定 ≥3.17，第一版按 3.21 验证。

路由策略的传递使用 `forward-auth.extra_headers`：把 `X-Cardo-Route-Id` 设为 APISIX 的 `$route_id`，身份服务按路由 ID 从控制面板读取/缓存该路由的资源、Scope 与保护类型。`upstream_headers` 只放 `Authorization`；`allow_degradation` 保持 false，`status_on_error` 设为 503，鉴权服务超时按验收实测调优。产品名推荐 Cardo（枢），待确认；确认后命名空间与头名统一为 Cardo。

## 约束

- 身份服务只在内网/mTLS 暴露，不面向公网；鉴权失败 fail-closed。
- 身份服务至少双实例，active-active；本地缓存 TTL 不超过内部 JWT 寿命（默认 60 秒）。
- `anonymous`（旧值 `public`）/ `session` 路由不启用 `forward-auth`，按现有语义剥离 Authorization。
- 自定义 Lua 插件只作为高 QPS 下的 cache-aside 优化，不作为第一版主链路；`ext-plugin` 只在需要读取请求/响应体时考虑。
- APISIX 升级必须同步验证 `forward-auth`、`upstream_headers` 与头剥离行为。

## 后果

- 每个 `bearer` 请求多一次内部鉴权调用；第一版用本地缓存压低延迟，5k RPS 目标需要在验收中实测。
- 身份服务成为独立的 HA 组件，需要自己的健康检查、指标与部署单元。
- 内部 JWT 的撤销仍按短 TTL 有界延迟；opaque 令牌撤销在每次 forward-auth 时实时检查。
