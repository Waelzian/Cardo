# API Key 消费者作为第三种保护类型

> 状态：accepted（2026-11-22）。M2.5 实施。

## 背景

M2 只有 `bearer`（Cardo opaque 令牌经 forward-auth 兑换）与 `anonymous` 两种保护类型。服务间调用虽然可以用 `client_credentials` 获取 opaque 令牌，但对不需要 Scope、受众和令牌寿命的简单上游，API Key 是更低成本的接入方式，也是 API 网关的标配能力。APISIX 的 `key-auth` 插件与 `consumer` 资源可以承载这种凭据，但默认不隐藏 key，也不限制哪些消费者可用。

## 决定

- **新增第三种保护类型 `api_key`**，与 `bearer`、`anonymous` 并列；一条 HTTP 路由三选一。
- **消费者是网关凭据主体**：部署级对象，字段只有 username（不可变 slug，作为 APISIX 标识）、显示名、启停、可选消费者组、创建人；不是 OIDC 客户端，不绑定 IdP，不携带资料、Scope、令牌寿命或同意。
- **凭据一消费者多把**：一个消费者可挂多个 API Key，支持双 key 轮换、单独撤销、设置过期；key 由系统生成（或导入且长度不低于 32），加密存储，列表只显示前缀，明文只在创建响应中出现一次。`hide_credentials` 固定为 true，上游永远看不到 key。
- **凭据是独立资源**：多把 key 落在 `/consumers/{username}/credentials` 的 credential kind，consumer 自带插件只负责启用 key-auth；发布顺序 consumer_group → consumer → credential → route，删除逆序；漂移、补偿、克隆都按 credential 处理。APISIX key-auth 没有 TTL，过期与撤销通过 `source=credential_sync` 的系统发布在 60 秒内从数据面移除。

> 2026-11-30 扩展：消费者凭据改为通用 APISIX 消费者凭据模型（`type` + `config` + 密文字段），key-auth 只是其中一种；native/hybrid 的 native 路由可使用 `basic-auth`、`jwt-auth`、`hmac-auth` 等消费者插件。见 [ADR-0040](0040-auth-planes-and-native-credentials.md)。
- **路由必须显式绑定消费者**：绑定模式二选一——按消费者组（`consumer-restriction` 的 `consumer_group_id` 白名单）或按消费者（`consumer_name` 白名单），至少一项；不提供"全部消费者"默认。因为同一插件在一条路由上只能有一份配置，两种模式不允许混选。
- **api_key 路由不设 Scope**：授权语义是"持有有效 key 且被该路由绑定"，Scope 仍只属于 `bearer` 路由。
- **消费者与凭据进入统一管线**：快照 kind 为 `consumer`/`credential`/`consumer_group`，发布时组先于消费者、消费者先于凭据、凭据先于路由写入，删除逆序；漂移、对账、补偿、克隆都覆盖。凭据 key 进入 `snapshot_secrets`，不进入快照正文、步骤、观测或日志。克隆复制消费者与组的结构，但不复制 API Key（需重新签发）。
- **按消费者限流**：类型化插件表单允许“按调用方限流”，保存为 `key_type=var` + `key=consumer_name`，仅当路由保护类型为 `api_key` 时可选；APISIX 3.21 的 `key_type` 没有 `consumer` 枚举值。

## 考虑过的替代方案

- **消费者绑定 IdP service client**：看似统一身份，但 API Key 的撤销发生在 APISIX 侧，IdP 停用无法实时传导，会制造"已停用但仍可用"的假统一；自动创建无 resource/scope 的空壳 client 也会污染 IdP。否决。
- **默认允许全部消费者**：配置最省，但一个服务的 key 会打开同部署所有 api_key 路由。否决。
- **复用 `client_credentials` 代替 API Key**：需要 Scope、受众与令牌寿命，简单上游接入成本高。否决。

## 后果

- 出现两条机器身份路径：需要 Scope/受众/令牌寿命的调用走 OIDC `client_credentials`；只需要"一把 key 打开指定路由"的走 API Key。术语表分别定义，互不替代。
- 消费者与凭据的创建、轮换、撤销、绑定变更都要写审计；删除部署时随其他受管资源一起下线。
- 覆盖矩阵把 `basic-auth`、`jwt-auth`、`hmac-auth` 等列为"不开放，由 Cardo 身份链路覆盖"，避免并行身份源。
