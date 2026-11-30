# L4 流路由作为第二种路由类型，只允许无身份保护

> 状态：accepted（2026-11-22）。M2.5 实施；TLS 边界部分由 [ADR-0039](0039-stream-listener-profile.md) 修订（2026-11-28）。

## 背景

能力健全包含 TCP/UDP 转发。APISIX 的 L4 是独立子系统：`stream_routes` 资源、`stream_proxy.listen` 进程监听、以及 5 个 stream 插件（`ip-restriction`、`limit-conn`、`traffic-split`、`syslog`、`mqtt-proxy`）。stream 子系统没有 `forward-auth`，也没有 `key-auth`；监听端口是 `config.yaml` 的进程配置，Admin API 既写不了也读不到。本机 APISIX 当前是纯 HTTP 模式，写 `stream_routes` 会返回 400 `stream mode is disabled`。

## 决定

- **路由增加 `kind=stream`**，编译为 APISIX `stream_route`；与 HTTP 路由共用对象、列表、变更集、发布与对账，字段组与编译目标不同。
- **字段贴近 APISIX**：`server_addr`（可选）、`server_port`（我们的表单必填，避免省略后命中所有端口）、`remote_addr`（可选）、`sni`/`snis`（TLS 时）、`tls_passthrough`、上游集群、stream 插件。不引入部署级"监听端点"对象。
- **保护类型只有 `anonymous`**：`bearer`/`api_key` 在保存与编译期直接拒绝。L4 的身份能力只能来自网络层（`ip-restriction`、上游/监听侧 TLS），不能复用 HTTP 身份链路。
- **TLS 边界**：APISIX stream 的 TLS 终止证书来自进程级 `apisix.ssl.ssl_cert`，不是 `ssls` 资源；面板只管理 `sni`/`snis` 匹配与 `tls_passthrough`。TLS 终止与客户端证书校验属于部署配置，不在面板能力内。
- **stream 插件走同一插件目录机制**：只允许该部署已装载的 stream 插件；`mqtt-proxy` 通过 `protocol.name=mqtt` 配置。
- **发布预检**：`GET /apisix/admin/stream_routes` 返回 400 即判定 stream 模式未启用并阻断；对每个 `server_port` 从控制面板做 TCP 可达性探测，连不上给阻断或警告。
- **部署能力**：验收环境需要在 APISIX 配置中启用 `proxy_mode: http&stream` 与 `stream_proxy.listen`；面板不管理该配置文件，只在矩阵与部署说明中记录。

## 考虑过的替代方案

- **把 HTTP 保护类型套到 L4**：stream 子系统没有 forward-auth/key-auth，做不到，也不该假装做到。否决。
- **部署设置里声明监听端点清单**：监听是进程配置，声明一份清单只会与真实配置漂移；直接用 APISIX 原生字段 + 预检探测更准确。否决。
- **硬编码演示端口**：不可移植，且会把部署事实漏进用户表单。否决。

## 后果

- 路由模型出现两种 `kind`；界面用同一列表 + kind 筛选，表单按 kind 切换。
- L4 与 HTTP 共用「业务应用」分组，但 L4 路由不参与 IdP 资源绑定；只含 L4 路由却绑定资源的应用会给出提示。
- mTLS/客户端证书依赖 APISIX stream TLS 能力，列入覆盖矩阵的部署能力项；不可用时明确标注。
