# 重构 Phase 6：UI 与收口契约

> 状态：2026-12-06 已实施；待负责人全量本机验收。
> 方向：**瑞士信号（日间默认）+ 精密海图（夜间）**；页面级规范见 [Phase 6 页面细节设计规范](Phase6-页面细节设计规范.md)，令牌来源为 `web/src/shared/theme/tokens.css`。

## 1. 范围

- 按「节点 / 应用商店 / 部署 / 网关 / 身份 / 审计」重排面板 IA，迁移全部页面。
- 替换视觉方向：双主题、单一 `--c-*` 令牌、两级壳层、18px 页面标题、32px 标准控件、44px 表格行。
- 门户只做令牌与共享组件迁移，不改 IA 与任务流。
- 清理旧样式、旧令牌、`design-preview` 与不再使用的发布入口；后端只做无行为风险的依赖清理。
- 不新增业务功能；后端 API、权限名、数据库 schema 不变。

## 2. IA 与路由

一级模块：概览、节点、应用商店、部署、网关、身份、审计；平台设置为全局入口。

| 模块 | 路由 |
|---|---|
| 概览 | `/overview` |
| 节点 | `/nodes`、`/nodes/:serverId`、`/nodes/tasks`、`/nodes/tasks/:taskId`、`/nodes/alerts`、`/nodes/agent-updates`、`/nodes/agent-updates/:jobId` |
| 应用商店 | `/apps`、`/apps/packages/:id`、`/apps/packages/:id/deploy` |
| 部署 | `/deployments`、`/deployments/:id` |
| 网关 | `/gateway/{registry,environments,applications,routes,upstreams,certificates,certificate-bindings,consumers,global-plugins,plugin-packs,native-resources,releases,drift}` |
| 身份 | `/identity/{users,groups,roles,clients,resources,scopes,signing-keys,settings}` |
| 审计 | `/audit`、`/audit/observability`、`/audit/realtime` |
| 设置 | `/settings` |

旧路由保留客户端重定向：`/servers*`→`/nodes*`、`/apps/deployments*`→`/deployments*`、`/realtime`→`/audit/realtime`、`/security-audit`→`/audit`、`/gateway/observability`→`/audit/observability`、`/certificates`→`/gateway/certificates`、`/identity/certificate-issuers`→`/gateway/certificates?tab=issuers`、`/platform/settings`→`/settings`。

## 3. 实现落点

- **壳层**：`web/src/panel/components/shell/`；一级窄轨 68px + 二级导航 200px + 顶栏 56px；`≤1024px` 模块菜单，`≤900px` 抽屉；账号与主题切换在窄轨底部。
- **路由元数据**：`web/src/panel/routing.ts`；模块、权限、分组、面包屑、模块落点单一来源。
- **主题**：`web/src/shared/theme/theme.ts`、`tokens.css`；`panel/index.html` 与 `portal/index.html` 内联首屏脚本；`localStorage('cardo.theme')`，默认 day。
- **令牌**：`--c-*` 单一来源；旧 `--f-*`、`--bg/--ink`、`--font-ui` 已移除。
- **页面**：全部面板页面迁移到 `workspace-page` / `WorkspaceHeading` / `ResourceTable` / `FocusTabs`；应用商店与部署拆为两个模块；证书中心归网关；观测与实时大屏归审计。
- **门户**：`FocusPortalShell` 深色品牌帽 + 主题/语言切换；任务卡片内容高度；登录首字段自动聚焦；TOTP 满 6 位自动提交。
- **清理**：删除 `web/design-preview.html`、`web/src/panel/pages/design-preview/`、`shell-legacy-content`、`focusMode`；移除 `Cardo.GatewayControl` 中 `Certes`、`AlibabaCloud.SDK.Alidns20150109`、`DnsClient` 依赖；不删除 EF 历史迁移。
- **文档**：`DESIGN.md` 已按新系统重写；`PRODUCT.md`、`AGENTS.md`、`docs/README.md`、`docs/开发计划.md`、`docs/平台架构.md` 已同步；旧 `docs/UI重构方案.md` 标记为迁移对照。

## 4. 验收

### 4.1 构建

- `npm run build`（`tsc --noEmit` + panel + portal）通过。
- `dotnet build Cardo.slnx --disable-build-servers` 通过。
- `tools/refactor-phase6-accept.ps1 -SkipBuild` 通过（产物、主题脚本、令牌、健康检查、32 条路由 200）。
- `impeccable detect --json web/src/panel web/src/shared` 无发现。

### 4.2 路由与响应式

- 32 条业务路由全部渲染 h1；390px 全路由无页面级横向溢出。
- 1440/1280/1024/900/390 抽查无横向溢出；1024 模块菜单与 900 抽屉可用。
- 旧路由重定向全部到达新页面（见第 2 节）。
- 日间/夜间切换在面板与门户均可用；刷新后保持；全白 Logo 只出现在深色承载面。
- 验收截图：`.impeccable/review/desktop.png`（1440×900 网关注册表）与 `mobile.png`（390×844 概览）。

### 4.3 人工端到端

1. 管理员邀请用户 → 分配组/角色 → 查看会话 → 撤销会话。
2. 管理员创建上游 → 接入规则（Cardo/API Key）→ 发布 → 查看发布步骤 → 回滚/漂移。
3. 门户用户登录 → 选择账号 → 同意授权 → 设备激活 → 账户自助。

### 4.4 允许的例外

- 实时大屏数据层 `#00E5FF` / `#FF3B30`、终端视口深色、二维码黑白、遮罩层半透明；其余 UI 颜色必须走 `--c-*`。
- 历史 EF 迁移保留；旧 API `/api/control/audit`、`/api/control/route-policies`、`/api/control/gateway/probe` 本轮不删除，待确认无外部消费者后处理。

## 5. 演示步骤

1. `tools/dev-start.ps1 -Fast -Restart`（依赖容器已运行时）；自动检查 `tools/refactor-phase6-accept.ps1 -SkipBuild`。
2. 打开 `http://localhost:5080`，用 OIDC 登录。
3. 依次检查：概览 → 节点 → 应用商店 → 部署 → 网关（注册表/环境/接入规则/证书）→ 身份 → 审计。
4. 窄轨底部切到夜间，再切回日间；在 1024 与 390 宽度检查模块菜单与抽屉。
5. 按 4.3 的三条路径操作；门户使用 `http://localhost:5081`。
