# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Stack

React + TypeScript + Vite。前端位于 `web/`，按 feature 分层（`pages`、`api`、`hooks`、`components`、`theme`），由 Host 托管静态文件或独立部署；这是项目负责人确认的选择。

## Users

- **平台/IT 管理员与开发者/应用负责人并重**：同一个平台既服务节点纳管、应用部署、网关编排与身份运维，也服务 OIDC 接入、客户端配置与排障。两类用户共享导航与组件，深度操作与引导式流程都要兼顾。
- **审计员**：通过安全审计中心查询控制面变更、身份登录与网关拒绝日志；只读、可导出、按来源授权。
- **门户使用者**：全组织员工，用 SSO 登录业务系统、选择账号、同意授权、激活设备与管理自己的账号。门户只展示必要的页面文案，不展示任何业务信息或组织数据。

## Product Purpose

Cardo（枢）是单组织内部的基础设施纳管平台。任意 Linux/Windows 机器安装 `cardo-agent` 后成为算力池中的 Node；平台通过应用商店在节点上部署 Redis、MySQL、APISIX、Cardo IdP 等组件，并提供节点纳管、应用生命周期、网关编排、统一身份与安全审计。第一版前端交付节点/应用商店/部署、网关、身份与安全审计中心，以及用户门户。

## Positioning

Cardo 由三个运行时边界组成：**Cardo Control Plane**（管理面）、**Cardo IdP**（.NET 认证中心）、**APISIX Gateway**（数据面）。Cardo IdP 是默认身份源；客户端只持 opaque token，APISIX `cardo-auth` 插件通过 Redis 换取内部 JWT，上游只收内部 JWT。APISIX 是标准数据面，可由应用商店部署或外部接入；单组织、无多租户、不做 LDAP/SAML/SCIM 联邦。

## Operating Context

- 浏览器访问，桌面端为主；管理员会长时间停留，需要高密度表格、键盘可用、明确的状态、权限与审计线索。
- 门户是短时任务：登录、选择账号、同意授权、输入设备码、查看/管理自己的账号；页面停留时间短，文案必须直接。
- 本地开发（目标默认）：Control Plane `http://localhost:5080`，IdP `5081`，APISIX 数据面 `9080`、Admin `9180`，Redis `6379`；前端独立构建并由 Control Plane 托管或单独部署。具体端口在重构启动时固定。
- 中英双语，默认简体中文；代码、协议字段与技术标识保持英文。

## Capabilities and Constraints

- **节点纳管**：Linux/Windows 安装 `cardo-agent` 入池；提供遥测、服务/容器清单、文件、进程、WebSSH、受控命令与 Agent 自更新。
- **应用商店**：应用包目录、版本、部署、升级/回滚、健康检查与审计；第一版按单节点、标签/手动放置、host 端口、本地卷交付。
- **网关编排**：多 APISIX 实例统一注册（Managed/External）、业务模型编译、发布/补偿/对账/漂移、证书中心与插件管理。
- **统一身份**：Cardo IdP 提供 OIDC/OAuth2、用户/角色/客户端、会话与 MFA；`bearer` 走 opaque → 内部 JWT，`api_key`/`native`/`anonymous` 保留为独立认证平面。
- **安全审计中心**：联邦查询三个来源——控制面/配置审计、IdP 身份与登录审计、网关拒绝日志；不把数据面海量日志写入控制面库。
- 单组织、无多租户；不做 LDAP/AD/SAML/SCIM 联邦；不做公共插件市场或任意 Lua 上传。
- 第一版不做 Kubernetes/Nomad 级调度、overlay 网络、分布式存储；生产数据库建议外部托管。
- 界面文案中英双语，默认简体中文；两套文案必须同源维护。
- WCAG 2.1 AA；键盘全可用、可见焦点、对比度达标、表单标签与错误提示完整；支持最新两个版本的 Chromium/Firefox/Safari。
- 旧「石英」视觉与旧页面已迁至 `D:\tmp\mc609-legacy-2026-11-21`，不作为新界面的视觉依据。
- 单文件不超过约 250 行；页面按 domain 分目录，复杂表单拆子组件。

## Brand Commitments

- 产品名 **Cardo（枢）**：拉丁语“铰链/主轴”，控制面板是身份、流量与服务器的中轴。
- 正式 logo/字标由负责人提供，源文件在 `C:\Users\Wzl\.codex\visualizations\2026\11\21\01a1fe58-a895-7e60-9553-a00ee6922a8f\cardo-logo-assets`，应用副本在 `web/public/brand/`。
- **视觉方向（2026-11-29 确认）**：M2.8 用「聚焦操作」替换 The Monochrome Hinge。平台使用者和门户使用者同等重要：平台让当前工作区保有操作所需上下文，门户每屏完成一件事。平台重构沿用该视觉系统，信息架构按节点/应用商店/部署/网关/身份/审计调整；方向与规格见 [M2.8 UI 重构方案](docs/UI重构方案.md)。`DESIGN.md` 仍是现任实现的迁移基线，待新系统构建并完成评审后重写。
- **Logo 约束**：正式 logo 由负责人提供，应用副本在 `web/public/brand/`；不得重绘、改色或替换字体。若新方向使用浅色底，需负责人提供深色变体，或保留深色承载面承载白色 logo。

## Evidence on Hand

- 权威产品与架构文档：[docs/平台架构.md](docs/平台架构.md)（目标架构与重构基线）、[docs/控制面板-方案.md](docs/控制面板-方案.md)（重构前实现基线）、[docs/网关解耦与插件管理方案.md](docs/网关解耦与插件管理方案.md)、[docs/UI重构方案.md](docs/UI重构方案.md)；历史里程碑与审计见 [docs/archive/](docs/archive/)。
- 真实 API 与数据模型：`src/Cardo.Identity`、`src/Cardo.Host`、`src/Cardo.GatewayControl`、`src/Cardo.ServerControl`。
- 没有现成前端、真实用户截图或生产统计数据；界面中的演示数据必须标注为合成，不能编造客户、价格、性能或合规结论。

## Product Principles

1. **节点是资源，应用是能力**：平台不硬编码 Redis/MySQL/APISIX/IdP，能力由应用包定义；节点保持通用。
2. **控制面与数据面分离**：Control Plane 不在业务流量路径上；APISIX 执行转发与令牌兑换；IdP 是独立令牌权威。
3. **边界按数据所有权划分**：Control Plane、IdP、网关日志各自拥有数据；跨域走 API，不共享数据库。
4. **状态与后果可见**：权限、生效状态、审计与危险操作的再认证必须在界面上说清楚。
5. **审计按体量分层**：控制面/身份变更完整审计；数据面拒绝日志采样聚合，精确计数交给指标。
6. **双语同源**：中英文术语一致，切换语言不改变信息结构。

## Accessibility & Inclusion

WCAG 2.1 AA。键盘可完成全部操作，焦点可见且顺序合理；颜色对比度达标且不以颜色作为唯一信息载体；表单有显式标签、错误与帮助文本；支持最新两个版本的 Chromium、Firefox 与 Safari。
