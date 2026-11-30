# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Stack

React + TypeScript + Vite。前端位于 `web/`，按 feature 分层（`pages`、`api`、`hooks`、`components`、`theme`），由 Host 托管静态文件或独立部署；这是项目负责人确认的选择。

## Users

- **平台/IT 管理员与开发者/应用负责人并重**：同一个控制面板既服务日常身份、网关与服务器运维，也服务 OIDC 接入、客户端配置与排障。两类用户共享导航与组件，深度操作与引导式流程都要兼顾。
- **门户使用者**：全组织员工，用 SSO 登录业务系统、选择账号、同意授权、激活设备与管理自己的账号。门户只展示必要的页面文案，不展示任何业务信息或组织数据。

## Product Purpose

Cardo（枢）是单组织内部唯一的控制面板，统一管理身份（IdP）、网关（APISIX）与服务器代理。控制面板是产品核心，身份、网关、服务器是模块。第一版前端交付全局概览、身份管理与用户门户，帮助管理员完成日常配置与排障，帮助普通员工完成登录与账号自助。

## Positioning

一个控制面板同时管理身份、流量与服务器，而不是三套独立后台。身份链路采用客户端只持 opaque 令牌、APISIX `forward-auth` 调用 IdentityEdge、业务服务只收内部 JWT 的模型；不承诺把 APISIX 或第三方 IdP 的原始配置直接暴露给使用者。单组织、无多租户、不做 LDAP/SAML/SCIM 联邦。

## Operating Context

- 浏览器访问，桌面端为主；管理员会长时间停留，需要高密度表格、键盘可用、明确的状态、权限与审计线索。
- 门户是短时任务：登录、选择账号、同意授权、输入设备码、查看/管理自己的账号；页面停留时间短，文案必须直接。
- 本地开发：Host `http://localhost:5080`，APISIX 数据面 `9080`、Admin `9180`，IdentityEdge `5081`；前端独立构建并由 Host 托管或单独部署。
- 中英双语，默认简体中文；代码、协议字段与技术标识保持英文。

## Capabilities and Constraints

- M1-B 已交付范围：应用壳与导航、全局概览、身份管理（用户、组、角色、客户端、资源、Scope、签名密钥、平台/安全/OIDC 设置）、用户门户（登录、选择账号、同意、设备激活、账户自助）。
- 网关、服务器、审计页面随 M2/M3/M4 增加；本轮不建空模块，也不放不可用入口。
- 已有后端 API：`/api/control/overview`、`/api/identity/*`、`/api/auth/*`、`/api/account/*`、`/api/oidc/*`、`/api/setup/*`。
- 界面文案中英双语，默认简体中文；两套文案必须同源维护。
- WCAG 2.1 AA；键盘全可用、可见焦点、对比度达标、表单标签与错误提示完整；支持最新两个版本的 Chromium/Firefox/Safari。
- 旧「石英」视觉与旧页面已迁至 `D:\tmp\mc609-legacy-2026-11-21`，不作为新界面的视觉依据。
- 单文件不超过约 250 行；页面按 domain 分目录，复杂表单拆子组件。

## Brand Commitments

- 产品名 **Cardo（枢）**：拉丁语“铰链/主轴”，控制面板是身份、流量与服务器的中轴。
- 正式 logo/字标由负责人提供，源文件在 `C:\Users\Wzl\.codex\visualizations\2026\11\21\01a1fe58-a895-7e60-9553-a00ee6922a8f\cardo-logo-assets`，应用副本在 `web/public/brand/`。
- **视觉方向（2026-11-29 确认）**：M2.8 用「聚焦操作」替换 The Monochrome Hinge。面板使用者和门户使用者同等重要：面板让当前工作区保有操作所需上下文，门户每屏完成一件事。方向与规格见 [M2.8 UI 重构方案](docs/UI重构方案.md)。`DESIGN.md` 仍是现任实现的迁移基线，待新系统构建并完成评审后重写。
- **Logo 约束**：正式 logo 由负责人提供，应用副本在 `web/public/brand/`；不得重绘、改色或替换字体。若新方向使用浅色底，需负责人提供深色变体，或保留深色承载面承载白色 logo。

## Evidence on Hand

- 权威产品与架构文档：[docs/控制面板-方案.md](docs/控制面板-方案.md)、[docs/网关解耦与插件管理方案.md](docs/网关解耦与插件管理方案.md)、[docs/UI重构方案.md](docs/UI重构方案.md)；历史里程碑与审计见 [docs/archive/](docs/archive/)。
- 真实 API 与数据模型：`src/Cardo.Identity`、`src/Cardo.Host`、`src/Cardo.GatewayControl`。
- 没有现成前端、真实用户截图或生产统计数据；界面中的演示数据必须标注为合成，不能编造客户、价格、性能或合规结论。

## Product Principles

1. **控制面板是工作台**：先让任务完成得快、准、可核对，再谈表达。
2. **一个壳，三个模块**：身份、网关、服务器共享导航与状态语言，但边界清晰、不互相污染。
3. **管理与自助分离**：管理员看到完整上下文；门户只给必要文案与最少信息。
4. **状态与后果可见**：权限、生效状态、审计与危险操作的再认证必须在界面上说清楚。
5. **双语同源**：中英文术语一致，切换语言不改变信息结构。

## Accessibility & Inclusion

WCAG 2.1 AA。键盘可完成全部操作，焦点可见且顺序合理；颜色对比度达标且不以颜色作为唯一信息载体；表单有显式标签、错误与帮助文本；支持最新两个版本的 Chromium、Firefox 与 Safari。
