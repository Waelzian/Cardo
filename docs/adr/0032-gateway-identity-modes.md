# 网关身份模式与插件策略

> 状态：accepted（2026-11-27）。修订「认证插件一律不开放（身份链路覆盖）」的全局硬编码，改为部署级模式。

## 背景

M1–M2.6 的身份模型是：所有认证走 Cardo IdP，APISIX 只生成 `forward-auth`/`key-auth`，`basic-auth`、`jwt-auth`、`openid-connect` 等认证插件被列为「不开放（身份链路覆盖）」。这个模型适合 Cardo 自己的业务，但产品定位是通用网关：不能因为 Cardo 的身份链路而永久禁止 APISIX 原生认证能力。

同时，直接打开这些插件会产生并行身份源：绕过 Cardo 的会话、同意、Scope、撤销与审计。需要一种可配置、可审计、默认安全的边界。

## 决定

- **部署级 `identityMode`**：
  - `cardo`（默认）：保持现状；`bearer` 生成 forward-auth，`api_key` 生成 key-auth；APISIX 原生认证插件默认不开放；`route_policies` 生效。
  - `native`：不生成 Cardo 认证插件；允许 APISIX 原生认证插件；路由保护新增 `native`；`route_policies` 不生效。`forward-auth`、`key-auth`、`consumer-restriction` 可在 native 路由上手配，消费者凭据按 APISIX `consumer_schema` 管理（见 [ADR-0040](0040-auth-planes-and-native-credentials.md)）。
  - `hybrid`：按路由选择；`bearer`/`api_key` 走 Cardo，`native` 走 APISIX 插件；同一部署并存。只有 `native` 路由允许身份插件与手配系统认证插件，Cardo 路由仍拦截。
- **插件策略包**：`PluginSupport.IdentityCovered` 从全局硬编码改为 `cardo` 模式的默认策略包；`native`/`hybrid` 下可配置，保存/发布给出「绕过 Cardo 会话、同意、Scope、撤销与审计」警告。
- **系统生成插件**：`forward-auth`、`key-auth`、`consumer-restriction` 只在 `cardo` 模式生成；`traffic-split`、`proxy-rewrite` 按模式切换系统段保护。
- **不安全插件**：`serverless-*`、`ext-plugin-*`、`script`/`filter_func` 默认关闭；部署级 `unsafePluginsEnabled` + MFA + 双人审批 + 审计才可开启；开启后仍不允许上传任意代码，只能使用已安装插件/签名包。
- **审计边界**：`native` 路由的认证决策在 APISIX 日志/插件，不在 Cardo 审计；Cardo 只记录模式切换与配置变更。

## 考虑过的替代方案

- **保持全局硬编码**：实现最简单，但与「通用网关」定位冲突。否决。
- **默认 `native`**：最通用，但现有部署的身份链路需要全部重配，且失去 Cardo 的同意/Scope/撤销。否决，改为默认 `cardo`、按部署 opt-in。
- **只按路由切换、不设部署模式**：粒度太细，插件策略、系统生成、route_policies 无法一致；部署级模式更可解释。否决。

## 后果

- 新增 `gateway.deployments.identity_mode`、`unsafe_plugins_enabled`；路由保护新增 `native`。
- 能力矩阵、网关功能清单、控制面板方案需要标注「默认 cardo；native/hybrid 规划」。
- `native` 模式需要新的安全评审与界面警告；`hybrid` 需要按路由迁移工具。
- 不安全插件开启后，数据面代码执行风险由部署方承担；审计必须记录审批人与开关变更。
