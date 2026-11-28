# 四层监听档案与下游客户端 CA

> 状态：accepted（2026-11-28）。修订 [ADR-0029](0029-l4-stream-routes.md) 的 TLS 边界；Phase 4 实施口径。

## 背景

ADR-0029 认为 L4 监听是 APISIX 进程配置、面板不管理，且 stream TLS 终止证书来自进程级 `apisix.ssl.ssl_cert`。Phase 4 需要在面板里维护四层端口与 TLS 终止，并把 L4 双向 TLS 纳入证书生命周期。

APISIX 3.21 源码核对结果：

- stream TLS 终止由 `ssl_certificate_by_lua_block` → `apisix.ssl_phase()` → `router.ssl.match_and_set` 完成，证书来自 etcd `ssls` 资源并按 SNI 匹配；`apisix/cli/ops.lua` 自动写入 `ssl_PLACE_HOLDER.crt` 作为占位，不需要面板写进程级证书。
- `ssl.client.ca` + `ssl.client.depth` 在 stream 上下文同样生效（`reject_in_handshake=true`），可做下游 mTLS。
- 监听端口仍只能写在 `config.yaml`，Admin API 不能管理。

## 决定

- 新增部署级 **四层监听档案**（`gateway.stream_profiles`）：期望 `stream_proxy.tcp/udp` 条目（端口、`tls`、`tls_passthrough`）与 revision；由网关代理写入 `config.yaml` 并 reload/restart。
- 只管理 `stream_proxy` 与 `proxy_mode`；不管理 HTTP 监听、Admin/Control、`node_listen`、`ssl.listen`、PROXY protocol。
- TLS 终止证书继续走受管 `ssls` 资源（按 SNI），profile 不保存证书/私钥；ADR-0029 中「证书来自进程级 ssl_cert」的表述作废。
- **下游客户端 CA 放在证书资源**（`ssl.client.ca/depth`），对使用该证书的所有 SNI（HTTP 与 stream）生效；不在 listener 上配置客户端 CA。
- 应用前校验现有 `stream_routes.server_port` 必须被新档案覆盖；`tls=true` 时至少需要一张服务器证书。代理应用前探测宿主端口占用，失败恢复原容器与配置。
- 无代理时只生成配置片段与校验脚本，不显示「已应用」。
- 漂移：代理心跳上报实际 `streamProxy`，与已应用档案不一致时界面标记 `drift`，由人工重新应用或回滚。

## 后果

- 面板可以管理 L4 端口/TLS 终止，但代理必须能在 APISIX 主机上写配置并操作容器/服务；最小权限与备份仍是边界。
- 证书设置客户端 CA 会影响同一证书的所有 SNI（HTTPS 与 stream），界面必须警告。
- 新增监听端口在 Podman 发布端口模式下需要重建容器；执行器必须备份/恢复配置与已安装插件文件。
- 仍不提供 L4 通用用户认证；协议相关认证由 stream 插件或上游代理完成。
