# 网关业务对象与 APISIX 资源一一映射

> 状态：accepted（2026-11-22）。M2.5 实施。
>
> 2026-11-27 修订：`service`/`plugin_config`/`protos`/原始 JSON 的边界由 [ADR-0034](0034-native-resources-and-field-patches.md) 修订为「默认不使用；受控高级模式允许字段补丁与三类原生资源」；本 ADR 其余决定仍有效。

## 背景

M2 只把「业务应用、路由、上游集群、目标实例」编译成 APISIX 的 `upstream` 与 `route` 两类资源，TLS、消费者、全局规则和 L4 都没有对应的业务对象。能力健全要求既保留明确的业务语义，又能覆盖 APISIX 的资源面；如果继续在"业务模型"与"APISIX 对象"之间留一层含义不明的夹层，每加一项能力都要重新解释一次对应关系。

## 决定

- **每个用户可见的运行时对象都对应唯一一种 APISIX 资源**：
  - 路由（`kind=http`）→ `route`
  - 路由（`kind=stream`）→ `stream_route`
  - 上游集群 → `upstream`
  - 证书（`usage=server` 或 `client`）→ `ssl`
  - 消费者 → `consumer`
  - 消费者组 → `consumer_group`
  - 全局插件 → `global_rule`（每个部署一条单例）
- **业务应用不是运行时对象**：只做路由分组与可选的 IdP 资源绑定，永不编译为 APISIX `service`；第一版不使用 `service`、`plugin_config` 对象。
- **目标实例是编辑视图**：仍按主机、端口、权重、启停维护，编译进 `upstream.nodes`，不成为独立 APISIX 资源。
- **路由是一个对象、两种 `kind`**：共用列表、变更集、发布与对账；`kind` 决定字段组与编译目标，快照 kind 分别为 `route`、`stream_route`。
- **上游选择是路由的一等字段**：路由持有"主集群 + 可选分流规则（条件 + 加权集群）"，编译为 `traffic-split` 插件并引用多个 `upstream_id`，不允许用户在插件表单里手填集群 ID。
- **证书按用途区分**：`server` 用于 TLS 终止并按 SNI 绑定域名；`client` 供上游 mTLS 的 `upstream.tls.client_cert_id` 引用。
- **消费者是网关凭据主体**：部署级对象，不绑定 OIDC 客户端，不参与 Scope 与令牌签发（见 ADR-0028）。
- **发布引擎只认 `kind + body`**：新增对象类型只增加快照 kind、apply 顺序与校验，不改变发布、补偿、漂移与对账引擎。

## 考虑过的替代方案

- **业务应用编译为 APISIX `service`**：可以给应用级插件/上游继承提供运行时载体，但第一版不做应用级继承，`service` 只会多一层无收益的运行时对象，并让克隆、发布、对账多一种边界。否决。
- **统一 `kind + spec JSONB` 资源表**：模型最统一，但会丢掉证书域名唯一性、消费者 key 唯一性、L4 端口合法性这类关系约束，业务语义也会退化成标签。否决。
- **直接暴露 APISIX 原生对象与原始 JSON**：能力最全，但对账、漂移、补偿与回滚都失去可解释的期望值。否决。

## 后果

- 新增 `gateway.certificates`、`gateway.consumers`、`gateway.consumer_groups`、`gateway.consumer_credentials`、`gateway.global_plugins`、`gateway.snapshot_secrets`、`gateway.plugin_secrets` 等表；路由表用 `kind` 区分 HTTP 与 L4，快照与受管资源增加 `stream_route`、`credential` kind。
- 签发配置是平台级对象，放 `control.certificate_issuers`，不随部署克隆；部署级证书只引用它。
- 证书、消费者、全局插件与 L4 路由都进入同一套发布、变更集、漂移与克隆语义。
- 覆盖矩阵必须逐项列出对象与字段的支持方式；未映射的 APISIX 对象（`service`、`plugin_config`、`protos`、`secrets`）写明不做的理由。
