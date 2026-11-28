# 网关代理协议与安装执行器

> 状态：accepted（2026-11-28）。Phase 4 实施口径；补充 [ADR-0033](0033-plugin-packages-and-panel-installation.md) 的协议与执行器细节。

## 背景

插件包安装需要把 `.lua` 文件写入 APISIX 主机、修改 `conf/config.yaml` 并 reload/restart。Admin API 不能完成这些操作；面板直接写数据面文件会让控制面持有 root/宿主权限，攻击面过大。ADR-0033 已决定使用独立网关代理与可插拔执行器，但没有确定协议、身份与首个执行器。

## 决定

- **代理运行时**：Go 单二进制 `cardo-agent`，放在根目录 `agent/`；M3 服务器代理可在同一 module 扩展。代理主动连接面板，面板不主动访问代理。
- **协议**：HTTPS + JSON，版本化 `/agent/v1`；TLS 1.2+，服务端证书 SHA-256 指纹固定；入网后使用 mTLS 客户端证书。命令长轮询领取，结果回报；命令有租约、超时、幂等 ID。
- **入网与证书**：部署级一次性 token（15 分钟、单次、SHA-256 入库）；面板 CA 签发 90 天 ECDSA P-256 客户端证书（SAN URI `cardo:agent:<id>`）；续期保留旧序列号 24 小时；撤销后请求立即 401。
- **命令白名单**：`plugin.install/uninstall/rollback/verify/reload`、`stream.applyProfile/verify`、`status`；代理只执行固定 argv，不提供任意 shell。
- **执行器**：本阶段实现 `BundleInstaller`（面板生成 tar.gz + 脚本 + 配置片段，无代理时下载）与 `PodmanInstaller`（`podman cp/exec/restart`，最小权限）。Systemd/K8s 等有环境后再接入，不写占位实现。
- **配置修改**：代理用 `yaml.v3` Node 保留其他键与注释，只改 `apisix.extra_lua_path`、顶层 `plugins`/`stream_plugins`、`apisix.stream_proxy` 与 `proxy_mode`；改前备份，失败恢复。插件变更使用 restart 确保新 Lua 被加载；stream 监听可用 reload。
- **安装成功标准**：面板在所有代理回报成功后调用 APISIX Admin `/plugins/list` 验证插件已装载；失败自动补偿回滚。文件写完但未装载不算成功。
- **包签名**：Ed25519 覆盖 `name/version/apisixVersionRange/files` 的规范化文本；代理再次校验归档 sha256 与签名。

## 考虑过的替代方案

- **gRPC/protobuf**：与 ADR-0019 的 M3 服务器代理更一致，但需要 protoc/双端代码生成与更多工具链；网关代理命令数量少、排障优先，本期选 HTTPS/JSON。M3 若统一，可再评估迁移。
- **面板直接 podman/SSH**：实现快，但控制面获得数据面 root 权限，否决。
- **只做 BundleInstaller**：安全但无法满足「有代理时一键安装/回滚」；保留为降级路径而不是唯一方案。

## 后果

- 面板被攻破等价于可向数据面部署代码；必须保持签名、双人审批、部署开关、MFA、审计与回滚。
- 需要维护 CA、代理证书、token 与命令队列；代理升级通道独立于 .NET 服务。
- `extra_lua_path`/`plugins` 显式列表会替换 APISIX 默认清单；安装时以当前已装载插件 + 新插件写入，需在文档中说明。
