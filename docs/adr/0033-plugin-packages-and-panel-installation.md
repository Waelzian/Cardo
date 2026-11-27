# 插件包与面板安装

> 状态：accepted（2026-11-27）。面板从「只配置已安装插件」扩展为「受控安装插件包」；环境未知时先做环境无关部分。

## 背景

APISIX Admin API 不能上传插件代码。插件必须在 APISIX 进程启动/重载时从插件目录加载，`config.yaml` 的 `plugins:` / `stream_plugins:` 列表还要包含它。用户希望面板直接安装自定义插件，减少手工运维；但这等于把面板变成远程代码部署系统，需要新的信任边界。

面板安装的目标环境尚未确定（Podman 本机、Kubernetes、宿主机 APISIX 都可能），不能把实现绑死在某一种运行时上。

## 决定

- **插件包格式**：`plugin-name-version.tar.gz` + `manifest.json`（name/version/apisixVersionRange/files+sha256/schema/metadataSchema/positions/encryptFields/docsUrl/signature）。禁止路径穿越、禁止覆盖内置插件。
- **面板侧**：上传、manifest 校验、签名校验、包存储（加密）、版本列表、审批（MFA，生产可双人）、目标选择、灰度、回滚、审计。
- **网关代理**：独立进程，mTLS 连接面板，能力握手（OS、容器运行时、APISIX 路径、可写目录、reload 方式）；版本化命令 `Stage/Install/Reload/Verify/Rollback/Uninstall/Status`。
- **执行器可插拔**：`BundleInstaller`（默认，生成安装包 + 脚本/部署片段，不需要特权）；`PodmanInstaller`/`DockerInstaller`、`SystemdInstaller`、`KubernetesInstaller` 按环境后续接入。
- **环境未知时的行为**：只实现 `BundleInstaller` 与代理协议骨架；面板在代理上报兼容执行器前只显示「下载安装包」，不显示「一键安装」。
- **安装/卸载安全**：签名 + 校验和；最小权限；卸载前检查路由引用；失败回滚文件与配置；审计每一步。
- **stream 插件同一流程**：安装后加入 stream 插件清单，探测到后进入 stream 插件目录与路由表单。

## 考虑过的替代方案

- **只做安装包 + 脚本**：安全、无特权，但用户认为不够方便。保留为默认降级路径，不作为唯一方案。
- **面板直接 SSH/写文件**：实现快，但面板需要数据面 root 权限，攻击面过大。否决。
- **只做派生镜像 + 重新部署**：不可变基础设施友好，但需要镜像仓库/CI，且每次插件变更都要重建；可作为 K8s 执行器的一种实现，不作为唯一方案。

## 后果

- 新增 `control.plugin_packs`、`gateway.plugin_overrides`、插件包存储与审批状态；新增网关代理组件（可与 M3 服务器代理共用契约）。
- 面板被攻破的影响升级为「可向数据面植入代码」，必须按高安全等级保护：MFA、审批、签名、审计、最小权限。
- 需要维护 APISIX 版本兼容范围与插件包签名密钥；升级 APISIX 后重新探测/验证。
