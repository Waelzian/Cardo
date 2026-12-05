# Phase 2 契约：网关令牌热路径（cardo-auth）

> 状态：2026-12-04 已实施，`tools/refactor-phase2-accept.ps1` 自动验收通过；IdentityEdge 已从解决方案删除，源码不再保留。
> 决策见 [ADR-0046](adr/0046-cardo-auth-redis-first-with-idp-resolve-fallback.md)；目标架构见[平台架构](平台架构.md) §5。
> 本文件是 Phase 2 的实现与验收口径；Phase 1 的 IdP 独立服务必须先验收通过。

## 1. 范围

**交付**

- IdP 令牌映射写入 Redis、撤销墓碑、内部 resolve/refresh 端点。
- `cardo-auth` APISIX Lua 插件：Redis 优先、单飞续签、resolve 兜底、熔断限流、RoutePolicy 校验、内部 JWT 注入。
- 控制面把 RoutePolicy 编译进路由插件配置，移除 `forward-auth` 与 `IdentityEdge` 热路径。
- 指标、日志打标与验收脚本。

**不做**

- 不改变 opaque token 的签发与 OIDC 协议。
- 不在网关本地签 JWT；不把签名私钥下发到 APISIX。
- 不把数据面拒绝日志写入控制面 PostgreSQL。

## 2. Redis Key 契约

```text
cardo:tok:{sha256(opaque)}        Hash
  jwt           内部 JWT（IdP 预签名）
  jwt_exp       内部 JWT 过期时间（epoch）
  opaque_exp    opaque 令牌过期时间（epoch）
  sub / client_id / resource / scope / sid
  ver           版本号，刷新/轮换递增

TTL = opaque_exp - now（关键：不是 JWT 寿命）

cardo:tok:{hash}:lock             SET NX PX 3000
cardo:tok:{hash}:rev              撤销墓碑，TTL = opaque 剩余寿命
```

- Key TTL 锚定 opaque 到期；JWT 过期只更新 `jwt/jwt_exp`，不删除 Key。
- `ver` 用于刷新并发乐观锁；墓碑存在时 resolve/refresh 必须返回 inactive，禁止撤销令牌复活。
- 所有写操作 `HSET` + `EXPIREAT opaque_exp`；不延长 Key 寿命。
- Lua 脚本用 `redis.call('TIME')` 取时间；Redis 必须 `noeviction`。

## 3. IdP 内部 resolve/refresh

```text
POST /api/internal/tokens/resolve
Authorization: Bearer <InternalApi:Token> 或 mTLS
X-Cardo-Gateway-Id: gw-prod-1

{
  "token_hash": "<sha256(opaque)>",
  "force_refresh": false,
  "ver": 3
}
```

响应：

```json
{
  "active": true,
  "internal_jwt": "<JWT>",
  "jwt_exp": 1770000060,
  "opaque_exp": 1770003600,
  "sub": "...",
  "client_id": "...",
  "resource": "https://api.example.com",
  "scope": "orders.read",
  "sid": "...",
  "ver": 3,
  "elevated_at": 1769999000,
  "mfa_available": true
}
```

- `force_refresh=true` 时 IdP 校验 `ver` 后重新签内部 JWT 并递增 `ver`；否则只返回当前映射（不存在则按需签发并写 Redis）。
- 只允许网关服务身份与内网来源；响应不得进入公共访问日志。
- 标准 `/connect/introspect` 不返回 `internal_jwt`；它服务控制面板 BFF 与其他受信机密客户端，且只允许查自己签发的令牌。

## 4. cardo-auth 算法

```text
1. 取 Authorization: Bearer <opaque>；缺失 → 401 invalid_token（剥离 Authorization）
2. hash = sha256(opaque)
3. Redis HMGET cardo:tok:{hash} jwt jwt_exp opaque_exp ver ...
   ├─ 连接失败 → 进入 5
   ├─ 命中：
   │   ├─ cardo:tok:{hash}:rev 存在 → 401 invalid_token
   │   ├─ jwt 未临近过期 → 校验 RoutePolicy → 注入 → 放行
   │   └─ jwt 临近过期：
   │       ├─ SET NX PX 3000 lock
   │       ├─ 抢到 → resolve(force_refresh=true) → 回写 → 放行
   │       └─ 未抢到 → 等待 50–100ms 重读 Redis，不调 IdP
   └─ 未命中/已过期 → resolve(force_refresh=false) → 回写 → 放行
4. resolve 返回 inactive → 401 invalid_token
5. Redis 故障：
   ├─ 熔断器关闭 → resolve（超时 500ms/1s）→ 回写尽力而为 → 放行
   └─ 熔断器打开 / IdP 失败 → 503 temporarily_unavailable
6. 任何情况下：剥离客户端原始 Authorization；只注入内部 JWT
```

RoutePolicy 校验：

- `resource` 必须等于 token 的 `resource`（或平台级 issuer，按路由配置）。
- `method_scopes` 按 HTTP 方法取 Scope 列表；缺失方法 → 403 `method_not_allowed`。
- Scope 不足 → 403 `insufficient_scope`。
- `anonymous` 路由不进入 `cardo-auth`；`api_key` 走 `key-auth`；`native` 走 APISIX 原生插件。

## 5. 失败语义

| 场景 | 行为 |
|---|---|
| Key 不存在，resolve active | 回写后放行 |
| Key 不存在，resolve inactive | 401 `invalid_token` |
| JWT 有效 | 直接放行，无 IdP 调用 |
| JWT 临近过期，抢到锁 | resolve(force_refresh) 后放行 |
| JWT 临近过期，未抢到锁 | 短暂等待后重读 Redis |
| Redis 连接失败，熔断关闭 | resolve 兜底，限流 |
| Redis 连接失败，熔断打开 | 503 `temporarily_unavailable` |
| IdP resolve 超时/失败，旧 JWT 仍有效 | 继续使用旧 JWT |
| IdP resolve 失败，JWT 已过期 | 503 |
| 墓碑存在 | 401 `invalid_token`，不复活 |
| Scope/资源不匹配 | 403 `insufficient_scope` / `invalid_token` |
| 方法未配置 Scope | 403 `method_not_allowed` |

## 6. 熔断与限流（默认值，可配）

| 参数 | 默认 | 说明 |
|---|---|---|
| `resolve_connect_timeout_ms` | 500 | 连接 IdP 超时 |
| `resolve_read_timeout_ms` | 1000 | 读取超时 |
| `breaker_failure_threshold` | 5 | 连续失败次数 |
| `breaker_open_seconds` | 5 | 熔断窗口 |
| `fallback_rate_per_gateway` | 50 r/s | Redis 故障时的本地令牌桶 |
| `refresh_lock_ttl_ms` | 3000 | 单飞锁 |
| `refresh_wait_ms` | 100 | 未抢到锁的等待 |

## 7. 指标与日志

指标（低基数）：

```text
cardo_auth_requests_total{gateway,route,plane,result,reason,status}
cardo_auth_redis_duration_seconds{gateway,result}
cardo_auth_resolve_total{gateway,result,trigger}
cardo_auth_refresh_total{gateway,result}
cardo_auth_breaker_open_total{gateway}
cardo_auth_mapping_write_failed_total{gateway,op}
cardo_auth_suppressed_total{gateway,reason}
```

日志只写 `ctx.cardo_auth` 结构化字段；`sub/client_id/request_id` 只进采样日志，不进 Prometheus label。不记录 opaque token、内部 JWT、Authorization、Cookie、完整 IP。

> 实现说明：指标注册在 APISIX prometheus exporter 的 registry，因此实际暴露名为 `apisix_cardo_auth_*`（APISIX 统一前缀）。`cardo-auth` 自带 plugin API `/apisix/plugin-api/cardo-auth/metrics` 输出 Prometheus 文本；Phase 5 已改用 APISIX prometheus export server（A 9091/B 9092）跨 worker 聚合，`cardo-auth-logger` 产生采样日志与 `cardo_auth_suppressed_total`/`cardo_auth_log_dropped_total`。

## 8. 验收

1. Redis 命中：连续请求不产生 IdP 调用；指标 `redis_hit`。
2. Redis miss：首次请求触发 resolve 并回写；第二次命中。
3. JWT 临近过期：并发 50 请求只产生 1 次 IdP 续签。
4. 撤销：删 Key + 墓碑；下一请求 401，墓碑过期前不复活。
5. Redis 停止：熔断关闭阶段 resolve 兜底；超过阈值后 503；Redis 恢复后自动回正常路径。
6. IdP 停止：Redis 命中请求继续；miss/过期请求按失败矩阵处理。
7. 方法/资源/Scope 不匹配：403 对应错误码。
8. `cardo-auth` 无文件写入、无日志网络 I/O；拒绝事件只打标。
9. 控制面发布后路由内联 RoutePolicy；`IdentityEdge` 不再收到 bearer 请求。
10. 与 APISIX 3.21 的兼容矩阵、插件版本校验、Managed/External 安装路径均有记录。

## 9. 迁移顺序

1. IdP 增加 Redis 写入器、墓碑、resolve/refresh 端点；标准 introspection 保持不变。
2. `cardo-auth` 插件与 APISIX 测试实例；先在 `bearer` 路由灰度。
3. 控制面 RoutePolicy 编译进路由配置；`forward-auth` 与 `IdentityEdge` 切换到只读/管理用途。
4. 删除 `IdentityEdge` 热路径与容器；保留历史审计。

## 10. 实现落点（2026-12-04）

**IdP**

- `src/Cardo.Identity/Settings/TokenMappingOptions.cs`：Redis 连接串、Key 前缀、操作超时。
- `src/Cardo.Identity/Stores/RedisTokenMappingStore.cs`：`HSET + EXPIREAT` 双 TTL、`ver` 乐观锁、撤销墓碑；写入失败只记录并继续签发。
- `src/Cardo.Identity/Services/InternalTokenService.cs`：签发/预烘焙写映射；`RefreshAsync` 按 `ver` 强制续签。
- `src/Cardo.Identity/Stores/TokenRevocationStore.cs`：撤销 access token 时同步删除映射并写 `:rev`；事务内按 fail-closed 处理。
- `src/Cardo.Identity/Endpoints/InternalTokenEndpoints.cs`：`POST /api/internal/tokens/resolve`，服务令牌 + 内网来源 + `X-Cardo-Gateway-Id`。

**cardo-auth**

- `deploy/apisix/plugins/cardo-auth.lua`：Redis 优先、单飞锁、resolve 兜底、熔断/本地令牌桶、RoutePolicy、JWT 注入、`ctx.cardo_auth` 打标与指标。
- APISIX 插件目录挂载/复制到 `/usr/local/apisix/apisix/plugins/cardo-auth.lua`；`config.yaml` 显式 `plugins` 列表包含 `cardo-auth`。
- 指标通过 plugin API `/apisix/plugin-api/cardo-auth/metrics` 暴露；Prometheus 名前缀为 `apisix_`。

**控制面**

- `CardoAuthOptions`（`Gateway:CardoAuth`）：Redis、resolve 地址/服务令牌、刷新/熔断/兜底参数。
- `CardoAuthCompiler.Apply` 把 resource、method_scopes、Redis/IdP 连接与刷新策略写入每个 bearer 路由；`cardo-auth` 为系统生成插件，不可手配、不可补丁覆盖。
- `IdentityEdge` 项目、容器与脚本已删除；`gateway.route_policies` 仅保留为编辑态读模型。

**本机环境**

- `cardo-redis` 容器（`noeviction`、不持久化；本地固定 IP `10.89.5.210`）；`deploy/compose/redis.yaml`。
- IdP 仍跑宿主机，开发时监听 `0.0.0.0:5081`；APISIX 容器通过 `--add-host cardo-host:<WSL 网关>` 访问，`dev-up.ps1` 每次启动自动解析网关。
- `tools/refactor-phase2-accept.ps1`：创建隔离部署、发布、校验 APISIX 路由配置、Redis 命中、401/403、撤销墓碑与指标。

**兼容与安装**

- 实测 APISIX `3.21.0-debian`；插件 `cardo-auth` 版本 `0.1`，依赖 `resty.http`、`resty.redis`、`resty.openssl.digest` 与 APISIX prometheus exporter。
- Managed（本机 `dev-up`）：复制 `deploy/apisix/plugins/cardo-auth.lua` 到 `/usr/local/apisix/apisix/plugins/`，`config.yaml` 的 `plugins` 列表包含 `cardo-auth`，重启后 `GET /apisix/admin/plugins/cardo-auth` 返回 schema。
- External：运营方按同一路径安装并重启，控制面发布前通过 Admin API 插件清单校验；插件版本与 APISIX 版本矩阵在 Gateway Registry（Phase 3）登记。
