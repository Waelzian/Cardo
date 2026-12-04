# cardo-auth：Redis 优先 + IdP resolve 兜底

> 状态：accepted（2026-12-04）。Phase 2 的令牌热路径决策；实现契约见[重构-Phase2-网关令牌热路径契约](../重构-Phase2-网关令牌热路径契约.md)。

## 背景

[平台架构](../平台架构.md) §5.4 原先规定 Redis 不可用时 `cardo-auth` 直接 503（fail-closed）。实际运行中 Redis 是 Tier-0 依赖，冷启动、主从切换、Key 被淘汰或 IdP 写映射失败都会让合法令牌瞬间不可用；对一个内部基础设施平台，这会把“缓存故障”放大成“全站鉴权故障”。

同时，标准 `/connect/introspect`（RFC 7662）不应返回内部 JWT：它是给控制面板 BFF 和其他受信机密客户端校验 opaque token 的公共协议端点，不是网关的令牌兑换接口。

## 决定

1. **Redis 优先**：`cardo-auth` 先按 `sha256(opaque)` 查 `cardo:tok:{hash}`；JWT 有效则只做 RoutePolicy 校验、注入内部 JWT、剥离原始 Authorization，不调用 IdP。
2. **临近过期单飞续签**：JWT 临近过期时用 Redis 锁 `SET NX PX 3000` + 双重检查，抢到锁的实例调 IdP 续签并回写；未抢到锁的实例短暂等待后重读 Redis，不穿透 IdP。
3. **未命中兜底 IdP resolve**：Redis Key 不存在或 JWT 已过期时，调用 IdP 专用的 `/api/internal/tokens/resolve`（mTLS 或服务令牌 + 内网限制），返回 `internal_jwt`、`jwt_exp`、`opaque_exp`、claims 与 `ver`；`cardo-auth` 尽力回写 Redis 后放行。
4. **Redis 不可用回退 + 熔断限流**：Redis 连接失败时允许回退到 resolve；必须带连接/读取超时、连续失败熔断（默认 5 秒）与按 `gateway_id` 的本地令牌桶。熔断打开或 IdP 也失败时返回 503 `temporarily_unavailable`，不返回 401。
5. **IdP 是唯一签名方**：`cardo-auth` 只读取/缓存/回写，不在网关本地签 JWT，不持有签名私钥。
6. **标准 introspection 保持干净**：`/connect/introspect` 只返回校验结果与 claims/权限，不返回内部 JWT；消费者是控制面板 BFF 与其他受信机密客户端，且只能查自己签发的令牌。`cardo-auth` 不使用该端点。
7. **撤销双写 + 墓碑检查**：IdP 撤销时删除 `cardo:tok:{hash}` 并写 `cardo:tok:{hash}:rev` 墓碑（TTL 锚定 opaque 剩余寿命）；`cardo-auth` 即使命中 Key 也要检查墓碑，避免旧 JWT 盖过撤销。墓碑写失败必须可重试并计入指标。
8. **写失败可观测**：IdP 签发/续签时 Redis 写失败仍返回令牌（不能阻塞登录），但必须计 `cardo_auth_mapping_write_failed_total`；否则热路径会静默退化为 resolve 兜底。

## 考虑过的替代方案

- **纯 fail-closed（Redis 故障直接 503）**：保护 IdP，但把缓存故障放大为全站鉴权不可用。否决。
- **扩展标准 introspection 返回内部 JWT**：污染 RFC 7662 语义，且让公共端点具备令牌兑换能力。否决。
- **cardo-auth 本地签发 JWT**：需要把签名私钥下发到每个 APISIX 节点，扩大密钥暴露面。否决。
- **Redis 故障时无限回退 IdP**：会把 IdP 拖进每请求热路径并引发雪崩。否决；只允许带熔断/限流的兜底。

## 后果

- 新增 IdP 内部端点 `/api/internal/tokens/resolve`；新增 Redis 令牌映射写入器与撤销墓碑。
- `cardo-auth` 需要 `lua-resty-http`、共享字典熔断/限流与 Redis 锁；插件复杂度上升，但热路径仍以 Redis 为主。
- Redis 故障时系统从“全站 503”变为“受控降级到 IdP”；IdP 容量与超时配置成为新的容量边界。
- 指标必须区分 `redis_hit`、`redis_miss_resolve`、`resolve_fail`、`breaker_open`、`mapping_write_failed`，否则无法判断是否长期退化。
- 标准 `/connect/introspect` 的消费者与配额独立治理：控制面板 BFF 为主，外部资源服务器需显式 allowlist，不默认放开。
