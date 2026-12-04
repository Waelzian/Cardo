# APISIX 能力覆盖矩阵

> 基线：APISIX 3.21.0-debian（本地部署 A/B 实测，2026-11-22）。HTTP 插件 109 个、stream 插件 5 个、镜像内另有 13 个未装载。本表是 M2.5「能力健全」的量化验收标准：每个已装载插件都必须有支持方式，或写明不开放的理由，不允许沉默缺失。
>
> **2026-11-28 Phase 4 更新**：插件包可安装签名 `.lua` 并加入 APISIX 顶层 `plugins`/`stream_plugins`；装载数会随自定义插件增加（本机 109→110）。四层监听档案管理 `stream_proxy.tcp/udp`（端口、`tls`、`tls_passthrough`）；stream TLS 终止使用 `ssls` 资源按 SNI（ADR-0029 的进程级证书表述由 [ADR-0039](adr/0039-stream-listener-profile.md) 修订）。Admin API 仍不能修改监听与插件代码，必须由网关代理执行。详见 [M2.7 实施与审计归档](archive/M2.7-实施与审计.md) Phase 4。
>
> **2026-11-28 Phase 2 更新**：插件密钥、全局/路由同名阻断、已装载过滤、`openapi-to-mcp`/`exit-transformer`/`server-info`/`node-status` 拒绝清单、stream `limit-conn` schema 驱动、边缘密钥密文化已实施；审计项 GW-01、GW-04、GW-06、GW-07、GW-14、GW-17 状态见 [M2.7 实施与审计归档](archive/M2.7-实施与审计.md) Phase 2。
>
> **2026-11-27 规划变更**：身份模式（[ADR-0032](adr/0032-gateway-identity-modes.md)）把「不开放（身份链路覆盖）」改为 `cardo` 默认策略，`native`/`hybrid` 按部署开放；原生资源（[ADR-0034](adr/0034-native-resources-and-field-patches.md)）修订 `services`/`plugin_configs`/`protos`/原始 JSON 的「否」；插件包/面板安装（[ADR-0033](adr/0033-plugin-packages-and-panel-installation.md)）与能力档案（[ADR-0035](adr/0035-capability-profile-and-data-plane-adapter.md)）见[网关解耦与插件管理方案](网关解耦与插件管理方案.md)。本表已按 Phase 2/3/4 更新。

## 支持方式

| 标记 | 含义 |
|---|---|
| **类型化** | 控制面板定义字段、类型、枚举与安全默认值，表单与校验最严格 |
| **schema 驱动** | 用 APISIX 插件 schema 生成通用表单，服务端做类型/必填校验，发布预检再调 schema/validate |
| **系统生成** | 由保护类型、路由绑定或一等字段编译，用户不可配置；UI 只读展示 |
| **不开放（身份链路覆盖）** | 默认 `cardo` 模式：第三方认证/鉴权插件由 Cardo IdP + 保护类型覆盖，避免并行身份源；`native`/`hybrid` 模式按部署开放（ADR-0032） |
| **不开放** | 执行任意代码、暴露内部接口或依赖未托管资源，明确不开放 |

## 资源对象

| APISIX 对象 | 支持 | 说明 |
|---|---|---|
| `routes` | 是 | 路由 `kind=http`；多路径、Host、方法、`vars`、来源网段、优先级、WebSocket、内联插件、`upstream_id` |
| `stream_routes` | 是 | 路由 `kind=stream`；监听地址/端口、来源地址、SNI、`tls_passthrough`、上游、stream 插件 |
| `upstreams` | 是 | 负载算法、节点、超时、重试、`pass_host`、主动/被动健康检查、连接池、上游 TLS、慢启动 |
| `ssls` | 是 | 服务端证书（SNI 绑定域名）与客户端证书（上游 mTLS）；私钥只在面板加密保存 |
| `consumers` | 是 | 消费者（username、显示名、启停、组）；只承载 `key-auth` 启用配置 |
| `consumer_groups` | 是 | 消费者组与组级插件配置 |
| `consumers/{username}/credentials` | 是 | 一消费者多把 API Key（独立 `credential` kind），支持轮换、过期与撤销 |
| `global_rules` | 是 | 每个部署一条单例「全局插件」，编译为一条 `global_rule` |
| `plugin_configs` | 原生资源 | M2.7 Phase 3 起可作为受控原生资源托管；路由经字段补丁 `plugin_config_id` 引用（ADR-0034） |
| `services` | 原生资源 | M2.7 Phase 3 起可作为受控原生资源托管；路由经字段补丁 `service_id` 引用（ADR-0034） |
| `protos` | 原生资源 | M2.7 Phase 3 起托管 proto；`grpc-transcode` 经 `proto_id` 引用（ADR-0034） |
| `secrets` | 否 | 不托管密钥管理器；外部 secret 由部署侧负责 |
| `plugin_metadata` | 是 | 部署级插件元数据，随草稿/发布/补偿/观测/漂移/克隆/回滚；无 labels，按“部署即实例”全量托管（ADR-0031） |
| `graphql_cost_decorations` | 否 | 3.21 新增子资源，不在本期范围 |

## 路由字段

| 字段 | 支持 | 说明 |
|---|---|---|
| `uris` | 是 | 一条路由多条路径；`uris` 只承载 exact/prefix，regex 与参数化路径由 `vars` 的 `uri` 正则表达式实现（`uris:["/*"]` + OR 条件） |
| `uri` | 否 | 统一编译为 `uris`；含 regex/参数化时使用 `/*` + `vars` |
| `hosts` / `host` | 是 | 精确域名与 `*.example.com` 通配 |
| `methods` | 是 | 多选；非空方法级 Scope 必须显式声明方法；启用 `cors` 时自动补 `OPTIONS` |
| `remote_addrs` / `remote_addr` | 是 | 来源网段 |
| `vars` | 是 | 结构化条件构建器编译为 lua-resty-expr；不给手写 Lua |
| `plugins` | 是 | 内联插件；系统段强制、用户段按目录 |
| `upstream_id` | 是 | 主集群；分流规则编译为 `traffic-split` 引用其余 upstream |
| `priority` | 是 | 整数 |
| `enable_websocket` | 是 | WebSocket 开关 |
| `status` | 部分 | 停用路由不编译；启用的路由固定 `status=1` |
| `timeout` | 补丁 | 受管模型不编辑；可经原生字段补丁设置，随发布合并 |
| `service_id` / `plugin_config_id` | 补丁 | 经原生字段补丁引用原生 service/plugin_config；引用目标必须存在 |
| `script` / `script_id` / `filter_func` | 否 | 执行任意 Lua，拒绝；字段补丁与原生资源也阻断 |

## 上游字段

| 字段 | 支持 | 说明 |
|---|---|---|
| `type` | 是 | `roundrobin`、`least_conn`、`chash`、`ewma`；APISIX 不做枚举校验，由面板拦截 |
| `hash_on` / `key` | 是 | `chash` 的 vars/header/cookie/consumer 键 |
| `nodes` | 是 | 节点映射；权重 1–1000；数组形式的 priority/metadata 不开放 |
| `scheme` | 是 | HTTP 路由：http/https/grpc/grpcs/ws/wss/kafka；L4 路由：tcp/udp/tls；按插件依赖校验 |
| `checks.active` | 是 | http/https/tcp |
| `checks.passive` | 是 | 被动健康检查；APISIX 要求与主动检查同时配置 |
| `keepalive_pool` | 是 | size / idle_timeout / requests |
| `timeout` | 是 | connect / send / read |
| `retries` / `retry_timeout` | 是 | 0–5 次重试与重试超时 |
| `pass_host` / `upstream_host` | 是 | pass / node / rewrite |
| `tls.verify` / `tls.client_cert_id` / `tls.ca_certs` | 是 | 客户端证书引用证书对象；内联私钥不开放 |
| `warm_up_conf` | 是 | 仅 roundrobin；慢启动 |
| `discovery_type` / `service_name` | 否 | 不做服务发现，节点为静态目标 |
| `name` / `desc` / `labels` | 部分 | 名称与描述由面板管理；labels 由系统写入 |

## HTTP 插件（109）

> 2026-11-30 修订：下表认证类插件的“不开放”指 Cardo 平面；`native`/`hybrid` 的 `native` 保护路由可按 ADR-0040 配置，消费者凭据按 APISIX `consumer_schema` 管理。

| 插件 | 类别 | 支持方式 |
|---|---|---|
| `key-auth` | 认证与安全 | Cardo 平面系统生成；Native 平面可手配 |
| `basic-auth` | 认证与安全 | Cardo 平面不开放；Native 平面可配置 |
| `jwt-auth` | 认证与安全 | Cardo 平面不开放；Native 平面可配置 |
| `hmac-auth` | 认证与安全 | Cardo 平面不开放；Native 平面可配置 |
| `jwe-decrypt` | 认证与安全 | Cardo 平面不开放；Native 平面可配置 |
| `ldap-auth` | 认证与安全 | Cardo 平面不开放；Native 平面可配置 |
| `ldap-auth-advanced` | 认证与安全 | Cardo 平面不开放；Native 平面可配置 |
| `wolf-rbac` | 认证与安全 | Cardo 平面不开放；Native 平面可配置 |
| `multi-auth` | 认证与安全 | Cardo 平面不开放；Native 平面可配置 |
| `openid-connect` | 认证与安全 | Cardo 平面不开放；Native 平面可配置 |
| `cas-auth` | 认证与安全 | Cardo 平面不开放；Native 平面可配置 |
| `saml-auth` | 认证与安全 | Cardo 平面不开放；Native 平面可配置 |
| `dingtalk-auth` | 认证与安全 | Cardo 平面不开放；Native 平面可配置 |
| `feishu-auth` | 认证与安全 | Cardo 平面不开放；Native 平面可配置 |
| `authz-casbin` | 认证与安全 | Cardo 平面不开放；Native 平面可配置 |
| `authz-casdoor` | 认证与安全 | Cardo 平面不开放；Native 平面可配置 |
| `authz-keycloak` | 认证与安全 | Cardo 平面不开放；Native 平面可配置 |
| `cardo-auth` | 认证与安全 | 系统生成（Cardo bearer 热路径） |
| `forward-auth` | 认证与安全 | Native 平面手工配置；Cardo 平面不再生成 |
| `opa` | 认证与安全 | Cardo 平面不开放；Native 平面可配置 |
| `attach-consumer-label` | 认证与安全 | schema 驱动 |
| `cors` | 访问控制与防护 | 类型化 |
| `ip-restriction` | 访问控制与防护 | 类型化 |
| `ua-restriction` | 访问控制与防护 | 类型化 |
| `referer-restriction` | 访问控制与防护 | 类型化 |
| `csrf` | 访问控制与防护 | 类型化 |
| `uri-blocker` | 访问控制与防护 | 类型化 |
| `acl` | 访问控制与防护 | schema 驱动 |
| `consumer-restriction` | 访问控制与防护 | 系统生成 |
| `chaitin-waf` | 访问控制与防护 | schema 驱动（依赖外部 WAF） |
| `public-api` | 访问控制与防护 | 不开放 |
| `data-mask` | 访问控制与防护 | 类型化 |
| `limit-req` | 流量控制 | 类型化 |
| `limit-conn` | 流量控制 | 类型化 |
| `limit-count` | 流量控制 | 类型化 |
| `graphql-limit-count` | 流量控制 | schema 驱动 |
| `traffic-split` | 流量控制 | 系统生成 |
| `traffic-label` | 流量控制 | schema 驱动 |
| `api-breaker` | 流量控制 | 类型化 |
| `workflow` | 流量控制 | schema 驱动 |
| `request-validation` | 流量控制 | 类型化 |
| `oas-validator` | 流量控制 | schema 驱动 |
| `mocking` | 流量控制 | 类型化 |
| `proxy-rewrite` | 请求与响应变换 | 类型化（系统段强制） |
| `response-rewrite` | 请求与响应变换 | 类型化 |
| `redirect` | 请求与响应变换 | 类型化 |
| `echo` | 请求与响应变换 | schema 驱动 |
| `body-transformer` | 请求与响应变换 | schema 驱动 |
| `fault-injection` | 请求与响应变换 | 类型化 |
| `degraphql` | 请求与响应变换 | schema 驱动 |
| `grpc-transcode` | 请求与响应变换 | schema 驱动（`proto_id` 必须指向本部署原生 proto，受管路由还要求 gRPC 上游） |
| `grpc-web` | 请求与响应变换 | schema 驱动 |
| `proxy-cache` | 缓存与压缩 | 类型化 |
| `graphql-proxy-cache` | 缓存与压缩 | schema 驱动 |
| `gzip` | 缓存与压缩 | 类型化 |
| `websocket-proxy` | 协议与传输 | schema 驱动 |
| `proxy-mirror` | 协议与传输 | 类型化 |
| `http-dubbo` | 协议与传输 | schema 驱动 |
| `kafka-proxy` | 协议与传输 | schema 驱动 |
| `real-ip` | 协议与传输 | 类型化 |
| `client-control` | 协议与传输 | 类型化 |
| `proxy-control` | 协议与传输 | schema 驱动 |
| `proxy-buffering` | 协议与传输 | schema 驱动 |
| `request-decompress` | 协议与传输 | schema 驱动 |
| `prometheus` | 可观测性 | 类型化 |
| `zipkin` | 可观测性 | schema 驱动 |
| `datadog` | 可观测性 | schema 驱动 |
| `request-id` | 可观测性 | 类型化 |
| `http-logger` | 可观测性 | schema 驱动 |
| `tcp-logger` | 可观测性 | schema 驱动 |
| `udp-logger` | 可观测性 | schema 驱动 |
| `kafka-logger` | 可观测性 | schema 驱动 |
| `rocketmq-logger` | 可观测性 | schema 驱动 |
| `syslog` | 可观测性 | schema 驱动 |
| `file-logger` | 可观测性 | schema 驱动 |
| `loki-logger` | 可观测性 | schema 驱动 |
| `elasticsearch-logger` | 可观测性 | schema 驱动 |
| `clickhouse-logger` | 可观测性 | schema 驱动 |
| `splunk-hec-logging` | 可观测性 | schema 驱动 |
| `google-cloud-logging` | 可观测性 | schema 驱动 |
| `sls-logger` | 可观测性 | schema 驱动 |
| `tencent-cloud-cls` | 可观测性 | schema 驱动 |
| `skywalking-logger` | 可观测性 | schema 驱动 |
| `loggly` | 可观测性 | schema 驱动 |
| `lago` | 可观测性 | schema 驱动 |
| `inspect` | 可观测性 | 不开放 |
| `example-plugin` | 可观测性 | 不开放 |
| `ai` | AI/LLM | 不开放 |
| `ai-proxy` | AI/LLM | schema 驱动 |
| `ai-proxy-multi` | AI/LLM | schema 驱动 |
| `ai-prompt-template` | AI/LLM | schema 驱动 |
| `ai-prompt-decorator` | AI/LLM | schema 驱动 |
| `ai-prompt-guard` | AI/LLM | schema 驱动 |
| `ai-request-rewrite` | AI/LLM | schema 驱动 |
| `ai-rag` | AI/LLM | schema 驱动 |
| `ai-aws-content-moderation` | AI/LLM | schema 驱动 |
| `ai-aliyun-content-moderation` | AI/LLM | schema 驱动 |
| `ai-lakera-guard` | AI/LLM | schema 驱动 |
| `ai-rate-limiting` | AI/LLM | schema 驱动 |
| `ai-cache` | AI/LLM | schema 驱动 |
| `serverless-pre-function` | 外部函数与代码执行 | 不开放 |
| `serverless-post-function` | 外部函数与代码执行 | 不开放 |
| `ext-plugin-pre-req` | 外部函数与代码执行 | 不开放 |
| `ext-plugin-post-req` | 外部函数与代码执行 | 不开放 |
| `ext-plugin-post-resp` | 外部函数与代码执行 | 不开放 |
| `openwhisk` | 外部函数与代码执行 | 不开放 |
| `openfunction` | 外部函数与代码执行 | 不开放 |
| `aws-lambda` | 外部函数与代码执行 | 不开放 |
| `azure-functions` | 外部函数与代码执行 | 不开放 |
| `openapi-to-mcp` | 外部函数与代码执行 | 不开放 |

统计：类型化 24（含 `proxy-rewrite` 系统段）、schema 驱动 50（含依赖外部 WAF 的 `chaitin-waf` 与依赖原生 proto 的 `grpc-transcode`）、系统生成 4、Cardo 平面覆盖 17（Native 平面可配置）、不开放 14。

### 插件位置与依赖

- **位置**：用户插件默认只挂路由；未知/自定义插件在 Phase 2 插件包中显式声明位置，未声明时只允许路由。全局插件只接受不依赖路由/消费者上下文的插件；消费者组只接受非认证插件；stream 只接受探测到的 stream 插件（APISIX 3.21 默认装载 `ip-restriction`、`limit-conn`、`mqtt-proxy`、`syslog`）。目录接口为每个插件返回位置、依赖与表单模式，表单按位置过滤。全局页不提供系统生成插件（`cardo-auth`、`key-auth`、`consumer-restriction`、`traffic-split`、`proxy-rewrite`）。
- **仅路由**：`cors`（预检依赖路由匹配，全局配置会导致 OPTIONS 404）。
- **依赖消费者**：`acl`、`consumer-restriction`、`attach-consumer-label`；按调用方限流使用 `key_type=var` + `key=consumer_name`，仅 `api_key` 路由可用。APISIX 3.21 的 `limit-req`/`limit-conn` 的 `key_type` 只有 `var`/`var_combination`，`limit-count` 额外支持 `constant`，没有 `consumer` 枚举值。
- **依赖上游 scheme**：`kafka-proxy` 要求 kafka，`websocket-proxy` 使用 ws/wss。
- **类型化字段覆盖**：24 个类型化插件已按 APISIX 3.21 schema 校正（`response-rewrite.headers.add` 为字符串数组、`api-breaker.max_breaker_sec` ≥ 3、`cors.max_age` 允许 -1、`redirect.ret_code` ≥ 200、`mocking.response_status` ≥ 100；limit 系列补 Redis/Cluster/Sentinel 连接字段与 `$变量` 数值）。目录外字段通过 JSON 模式提交时，若已探测 schema 则按 APISIX schema 校验并接受；非类型化插件在未探测 schema 时直接拒绝保存，类型化插件仍可用静态加密字段处理密钥。
- **保存期校验（2026-11-25）**：探测到 schema 时，类型化插件的最终配置始终执行面板内 schema 校验（含 `if/then/else` 条件必填与 `const`），错误带 `插件.字段` 路径；目录外字段保存放行但写入路由警告，APISIX 不拒绝未声明字段。
- **位置审计状态**：类型化插件的位置权限沿用默认三处（路由/全局/消费者组）与手工例外（`cors`、`proxy-rewrite`、`fault-injection`、链路追踪）；未知插件 2026-11-27 起只允许路由；逐插件运行时位置审计尚未完成（已知限制 DOC-06，随 M2.8 复核）。
- **未装载插件**：面板只列出网关实例已装载的插件；镜像内 13 个未装载插件见下节，启用它们属于部署配置变更。
- **同名冲突**：同一插件同时出现在全局与路由时，编译期阻断并列出冲突插件（2026-11-28 实施，审计 GW-04）。
- **系统段**：`proxy-rewrite` 的头部剥离段由保护类型生成，用户段不能覆盖。

### 元数据依赖

以下 27 个插件带 `metadata_schema`，M2.6 起由面板托管（[ADR-0031](adr/0031-manage-plugin-metadata.md)）：`authz-casbin`、`azure-functions`、`chaitin-waf`、`clickhouse-logger`、`cors`、`datadog`、`elasticsearch-logger`、`example-plugin`、`file-logger`、`google-cloud-logging`、`graphql-limit-count`、`http-logger`、`kafka-logger`、`lago`、`limit-count`、`loggly`、`loki-logger`、`oas-validator`、`prometheus`、`rocketmq-logger`、`skywalking-logger`、`sls-logger`、`splunk-hec-logging`、`syslog`、`tcp-logger`、`tencent-cloud-cls`、`udp-logger`。

- **面板开放**：24 个（`authz-casbin` 属身份链路覆盖，`azure-functions`、`example-plugin` 在拒绝清单，均不开放元数据）。
- **已支持**：元数据随草稿保存、编译、发布、补偿、回读、观测、漂移、克隆、回滚与下线；`limit-count` 响应头、logger 全局格式/队列、`cors.allow_origins` 引用表、`prometheus.disabled_labels` 等均可配置。
- **外部依赖**：`chaitin-waf` 的元数据可配置，但实际拦截仍依赖外部长亭雷池服务（M7 WAF 范围）。
- **约束**：元数据是实例级且无 labels，按“部署即实例”全量托管；`schema/validate/plugin_metadata` 在 APISIX 3.21 返回 500，预检跳过并以保存期 `metadata_schema` 校验与 PUT 兜底。

**加密字段**：插件 schema 声明 `encrypt_fields` 的字段（logger 认证、Kafka SASL、AI 供应商密钥、`kafka-proxy` 的 SASL 密码等）在面板管理表中加密存储、API 脱敏回显，并进入 `snapshot_secrets`；不进入快照正文、发布步骤、观测或日志。

## Stream 插件（5）

| 插件 | 支持方式 | 说明 |
|---|---|---|
| `ip-restriction` | 类型化 | L4 来源网段黑白名单，L4 的主要身份外保护手段 |
| `limit-conn` | schema 驱动 | L4 并发限制；使用 stream 子系统 schema，HTTP-only 类型化字段不暴露给 stream |
| `traffic-split` | 不支持 | APISIX 只在 HTTP 子系统实现 traffic-split；stream 路由配置分流会被保存/编译拒绝 |
| `syslog` | schema 驱动 | L4 日志 |
| `mqtt-proxy` | schema 驱动 | 按探测到的 schema 配置 `protocol_name`/`protocol_level`（HTTP route `protocol` 由原生资源补丁提供） |

**L4 TLS 边界**：stream TLS 终止使用受管 `ssls` 资源按 SNI（ADR-0039/Phase 4），不是进程级 `apisix.ssl.ssl_cert`；四层监听档案管理 `stream_proxy.tcp/udp`（端口、`tls`、`tls_passthrough`），下游客户端 CA 配在证书资源（`ssl.client.ca/depth`）。Admin API 仍不能修改监听与插件代码，必须由网关代理执行。

## 镜像内未装载（13）

`batch-requests`、`brotli`、`dubbo-proxy`、`error-log-logger`、`error-page`、`exit-transformer`、`gm`、`log-rotate`、`node-status`、`ocsp-stapling`、`opentelemetry`、`server-info`、`skywalking`。

其中 `exit-transformer`、`server-info`、`node-status` 与 `openapi-to-mcp` 已加入永久拒绝清单，即使装载也不在面板开放。

说明：Admin API 的 `plugins/list` 只报已装载插件。`config.yaml` 的 `plugins:` 会**替换**默认清单，启用任一未装载插件必须列出完整插件表，属于部署变更而不是面板操作。`exit-transformer` 执行用户 Lua，即使装载也保持不开放；`opentelemetry` 未做类型化，按 schema 驱动提供，当前部署默认未装载，需显式启用后才能发布使用。

## 明确不做

> 2026-11-28 更新：`services`、`plugin_configs`、`protos` 已由 [ADR-0034](adr/0034-native-resources-and-field-patches.md) 的原生资源托管（高级模式）；受管资源的未建模字段可经字段补丁发布；`grpc-transcode` 随原生 `proto` 开放；`secrets` 后续评估。原始 APISIX JSON 与任意 Lua 仍不开放。

- 多租户、LDAP/SAML/SCIM 联邦、原始 APISIX JSON 编辑、任意 Lua 脚本（`script`/`script_id`/`filter_func` 在补丁与原生资源中同样阻断）。
- 应用级 `plugin_config` 继承、`secrets`；`services`、`plugin_configs`、`protos` 以原生资源形式受控托管，`plugin_metadata` 由 M2.6 托管，见 [ADR-0031](adr/0031-manage-plugin-metadata.md) 与 [ADR-0034](adr/0034-native-resources-and-field-patches.md)。
- `session` 保护类型（M5）、审计查询页与指标页（M4）、WAF 策略管理（M7）。
- ACME HTTP-01（只做 DNS-01）、证书吊销列表（以替换/过期为主）。
- L4 TLS 终止与客户端证书校验（部署配置能力，不由面板管理）。

## 维护规则

- APISIX 升级或部署 `plugins:` 变更后，重新探测 `plugins?all=true` 并复核本表；新增插件按同一规则归类。
- 任何已装载插件都必须有支持方式；把插件改为"不开放"需要写明理由，并同步 ADR-0027。
- 类型化清单的增减同步更新 M2.5 方案与前端表单。
