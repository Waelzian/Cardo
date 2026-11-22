# 身份边缘补信任边界并审计鉴权决策

> 状态：accepted（2026-11-22）。M2.5 实施。

## 背景

`IdentityEdge` 是被 APISIX `forward-auth` 调用的内部 HTTP 服务，负责校验 opaque 令牌并返回内部 JWT。M2 的边缘只监听回环地址，代码里没有任何请求认证：任何能连到它的人，拿一个有效 opaque 令牌加任意 `route_id` 就能铸出内部 JWT，绕过 APISIX 的方法匹配、路由选择与限流。边缘也没有鉴权决策审计与指标；`forward-auth` 未配置 `client_headers`，401/403 的 `WWW-Authenticate` 到不了客户端；POST 形态会把整个请求体复制给边缘。

## 决定

- **共享密钥**：编译器在 `forward-auth.extra_headers` 中注入 `X-Cardo-Edge-Key`，边缘以常量时间比较校验；密钥按部署生成、可轮换、只存服务端配置。密钥会出现在 etcd 里，但能读 Admin API 的人本来就能改路由，不构成新增暴露面，写入威胁模型。
- **网络绑定**：边缘只监听回环或内网地址，不暴露公网；生产与 APISIX 处于同一私有网络。
- **请求形态**：`forward-auth` 改用 `request_method=GET`（不再复制请求体），配置 `max_req_body_size`；`client_headers=["WWW-Authenticate"]` 让质询回到客户端；`extra_headers` 增加 `X-Cardo-Method=$request_method` 与 `X-Request-Id=$apisix_request_id`。
- **方法级 Scope**：`route_policies` 的必需 Scope 从空格分隔串改为「方法 → Scope 列表」映射；边缘按 `X-Cardo-Method` 取对应 Scope，`HEAD` 复用 `GET`，未映射的方法 403。启用 `cors` 的路由编译期自动补 `OPTIONS`，预检由 cors 在 rewrite 阶段短路，不进入边缘。
- **审计与指标**：边缘对 401/403/503 逐条写审计（route_id、client_id、consumer、原因、request_id），并暴露计数指标；成功请求不逐条记录（量级不允许）。证书、签发配置、消费者、凭据、全局插件的创建/修改/删除/撤销同样写审计；凭据明文、私钥、DNS/ACME 凭据不得进入审计、发布步骤、观测表或日志。
- **OIDC 审计**：OIDC 的令牌签发与撤销同样补审计。
- **缓存**：路由策略缓存默认 10 秒，且不得超过内部 JWT 寿命；部署下线与策略变更通过短 TTL 收敛。
- **部署下线**：删除部署改为下线动作——先把该部署 `route_policies` 全部停用，再按逆序删除 APISIX 受管资源（stream_routes/routes → consumers → upstreams → ssls → global_rules），数据库记录保留 90 天。
- **手工策略接口收紧**：`/api/control/route-policies` 只允许非受管路由，写入前校验资源与 Scope 归属并写审计；受管路由 ID 一律拒绝。

## 考虑过的替代方案

- **仅靠内网隔离**：成本最低，但网络边界一旦被穿透就是完全裸奔。否决。
- **APISIX 到边缘的 mTLS**：`forward-auth` 没有客户端证书配置（只有 `ssl_verify`），需要额外的前置代理；列入后续加固项，不作为 M2.5 前提。
- **成功请求也逐条审计**：5k RPS 量级下不可行，且会把审计表变成访问日志。否决。

## 后果

- 部署凭据、边缘密钥、ACME 凭据都属于服务端 secret，统一加密存储、永不回显。
- 边缘的信任模型写进安全边界文档；APISIX 升级后需复核 `forward-auth` 字段（`client_headers`、`max_req_body_size`、`request_method`）。
- 鉴权拒绝从"只有 APISIX access log"变成"Cardo 审计可查"，为 M4 的审计页与指标页提供数据来源。
