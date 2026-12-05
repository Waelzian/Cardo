# Cardo Phase 6 前端重构讨论稿

> 日期：2026-12-05
> 用途：向其它 AI 说明 Cardo 前端的技术选型、现状设计与 Phase 6 重构边界，用于方案讨论与风险评审。
> 事实边界：以下内容来自仓库代码与现行文档；不包含生产数据、客户信息或未实现的能力。
> 代码分支：`refactor/platform-architecture`；工作区存在 Phase 5、证书中心、实时大屏等未提交改动。

## 1. 项目背景

Cardo（枢）是**单组织内部的基础设施纳管平台**，由三个运行时边界组成：

- **Cardo Control Plane**：唯一 Web UI 与管理 API，负责节点、应用商店、部署、网关注册表、证书、审计聚合与平台设置。
- **Cardo IdP**：独立 .NET 认证中心，负责 OIDC/OAuth2、用户/角色/客户端、会话、MFA、门户与身份审计。
- **APISIX Gateway**：数据面，负责转发与 `cardo-auth` 令牌兑换；可由应用商店部署，也可外部接入。

第一版前端交付：节点、应用商店、部署、网关、身份、安全审计中心，以及用户门户。

Phase 1–5 已实施并完成本机验收；**Phase 6 是最后阶段**，目标是：

1. 按「节点 / 应用商店 / 部署 / 网关 / 身份 / 审计」重排面板信息架构；
2. 迁移全部面板页面，清理旧代码、旧样式与不再使用的入口；
3. 完成全量本机验收。

## 2. 当前技术选型

| 层 | 选型 | 说明 |
|---|---|---|
| 构建 | Vite 7 + TypeScript 5.9 | `web/` 下两个独立入口：`vite.panel.config.ts`、`vite.portal.config.ts`；`npm run build` 先 `tsc --noEmit`，再分别构建 panel/portal |
| 框架 | React 19 + React Router 7 | 路由集中在 `web/src/panel/App.tsx`，使用 `<Routes>` 声明式路由，没有文件路由或框架层 |
| 服务端状态 | TanStack Query 5 | 查询、变更、轮询、失效刷新；没有 Redux/Zustand |
| 跨页状态 | React Context | 会话、i18n、Toast、网关部署作用域 |
| 样式 | 原生 CSS + CSS 自定义属性 | 32 个 CSS 文件，按组件/页面拆分；没有 Tailwind、CSS-in-JS 或第三方组件库 |
| 字体 | Geist Variable（本地打包） | `@fontsource-variable/geist`；中文回退 PingFang SC / Microsoft YaHei UI / Noto Sans CJK SC |
| 图标 | lucide-react | 统一线宽与尺寸 |
| 可视化/编辑器 | ECharts 6、xterm 6、CodeMirror 6 | 实时大屏与图表、Web 终端、JSON/插件 schema 编辑 |
| 其它 | qrcode、@codemirror/merge | MFA/通行密钥二维码、插件 JSON 差异 |
| 认证 | 面板 BFF Cookie + 门户 IdP origin | 面板只持 `cardo.panel`；`/api/panel/session` 提供用户、权限、issuer、break-glass 标记 |
| 托管 | Host 5080 服务 `web/dist/panel`；IdP 5081 服务 `web/dist/portal` | 开发时 Vite 5173 代理 `/api`、`/auth` 到 5080 |

## 3. 当前前端结构

### 3.1 入口与目录

```text
web/
  panel/index.html + main.tsx      # 面板入口
  portal/index.html + main.tsx     # 门户入口
  src/panel/
    App.tsx                        # 全部路由
    api/                           # 按领域拆分的 API 客户端
    hooks/                         # 会话、网关部署作用域
    components/shell/              # 壳层、侧栏、顶栏、账号菜单
    pages/                         # 概览、节点、应用、网关、身份、审计、设置、初始化
  src/portal/                      # 登录、MFA、选账号、同意、设备、注册、邀请、账户
  src/shared/
    components/                    # 共享 UI、布局、品牌、Step-up
    theme/                         # tokens.css / global.css / focus.css
    i18n/                          # 中英字典，按领域拆文件
    lib/                           # 权限、格式化、WebAuthn、returnUrl
    api/                           # HTTP 客户端与共享类型
```

### 3.2 路由与权限

- 面板约 **37 条显式业务路由**（含 2 条旧路径重定向），另有 `/login`、`/setup` 与 `*` 兜底。
- 路由级权限：
  - `/overview`：`platform.read`
  - `/servers*`：`servers.read`
  - `/apps*`：`apps.read`；部署向导 `apps.deploy`
  - `/gateway/*`：`gateway.read`；`/gateway/observability` 例外，使用 `platform.read`
  - `/identity/*`：`users.read`、`groups.read`、`roles.read`、`clients.read`、`resources.read`、`signing_keys.read`、`platform.settings.read`
  - `/certificates`：`certificates.read`
  - `/security-audit`：`audit.read`
  - `/platform/settings`：`platform.settings.read`
- 操作级权限：`servers.write/operate/terminal/files/approve`、`apps.write/deploy/approve`、`gateway.write/publish`。
- 后端 API 路径与权限名保持现状：`/api/servers`、`/api/apps`、`/api/gateway`、`/api/certificates`、`/api/security-audit`、`/api/observability`；权限名仍是 `servers.*`。

### 3.3 壳层

- 单列侧栏：248px，收起 72px；≤1024px 自动收起，≤900px 变抽屉。
- 侧栏 5 组：
  - 概览：总览、实时大屏、服务器
  - 应用商店：应用目录、应用部署
  - 网关：注册表、环境与实例、业务应用、接入规则、上游、证书绑定、调用方、全局插件、插件包、原生资源、发布、配置偏差、网关观测（13 项）
  - 身份：用户、用户组、角色、客户端、资源、Scope、签名密钥、身份设置
  - 平台：证书中心、安全审计、平台设置
- 顶栏 64px：面包屑、用户搜索（Ctrl/⌘K，实际固定跳 `/identity/users`）、网关环境/部署选择器、语言切换、账号菜单。
- `AppShell.tsx` 用硬编码路径决定是否进入“聚焦模式”；不匹配的页面包在 `shell-legacy-content` 中，继承旧字体/颜色。

### 3.4 页面模板

- 索引页：`WorkspaceHeading` + `f-summary` 摘要条 + 工具栏 + `ResourceTable` 语义表格 + 分页。
- 详情页：返回链接 + `WorkspaceHeading`（标题/状态/操作）+ `FocusTabs` 页签 + 分区内容。
- 表单/弹层：`Modal`、`WorkspaceSection`、`WorkspaceFields`、`ConfirmDialog`、`StepUpDialog`。
- 共享原语：`Button`、`FormControls`、`Feedback`（StatusBadge/EmptyState/Skeleton）、`FocusTabs`、`Toast`、`Pagination`、`CopyButton`、`SecretInput`、`JsonEditor`、`OtpSetup`。
- 页面方向契约在 `.impeccable/surfaces/`，按页面/模块记录 THESIS、OWN-WORLD、STORY、FIRST VIEWPORT、FORM、FINISH。

### 3.5 设计系统：两套令牌并存

| 系统 | 令牌 | 状态 |
|---|---|---|
| 旧「Monochrome Hinge」 | `--bg`、`--ink`、`--line`、`--font-ui` | `DESIGN.md` 与 `.impeccable/design.json` 仍描述这一套；壳层、门户、少数页面还在引用 |
| 现行确认「聚焦操作」 | `--f-bg: #131923`、`--f-panel: #202A38`、`--f-ink: #E8F2FA`、`--f-muted: #AFC1D2`、`--f-accent: #70E0CD`、`--f-line: #3D4B5C`、`--f-edge: #64788E` | 2026-11-29 负责人确认；`global.css` 与多数新页面已使用；`docs/UI重构方案.md` 是权威方向文档 |

「聚焦操作」的其它约束：

- 字体：Geist Variable；固定 rem 字阶，不用流体 `clamp()`。
- 尺寸：间距 4/8/12/16/24/32/48；控件圆角 2px，面板 8px；桌面行高 44px，窄屏主控件 ≥44px。
- 动效：状态过渡 180ms ease-out；不做页面入场编排；`prefers-reduced-motion` 直接切换。
- 颜色语义：错误 `#F7A3A5`、警告 `#FFBB6B`、成功 `#9DDAA8`、信息 `#ACCCFB`；状态必须带文字，不能只靠颜色。
- 响应式验收宽度：1440、1280、1024、900、390。

## 4. 现状问题清单（有代码证据）

1. **IA 不是目标六模块**：现为 5 组侧栏，网关 13 项挤在单列；平台组混用 `/certificates`、`/security-audit`、`/platform/settings` 三套 URL 前缀。
2. **10 个页面仍在 legacy 壳层**：`/servers` 及 6 个子路由、`/security-audit`、`/platform/settings`、`/gateway/observability`，加上 404 兜底。
3. **导航元数据重复**：`Rail.tsx` 与 `TopBar.tsx` 各自硬编码一份；`/servers*` 面包屑缺失，回退成 404 标题。
4. **权限入口缺口**：
   - `PanelGate` 允许清单不含 `apps.read`、`certificates.read`；
   - `homePathFor` 只覆盖 `platform.read`、`users.read`、`groups.read`、`gateway.read`、`servers.read`，不覆盖 `audit.read`、`apps.read`、`certificates.read`、`roles.read`、`clients.read`、`resources.read`、`signing_keys.read`、`platform.settings.read`；
   - `PERMISSIONS` 与 `permissionLabels` 未收录 `audit.read`、`certificates.*`。
5. **令牌双轨**：旧 `--bg/--ink` 与 `--f-*` 并存；`shell-legacy-content` 仍用旧字体/颜色。
6. **跨模块样式命名**：应用商店、审计、服务器都复用 `identity-workspace` 这个身份模块的类；`IdentityWorkspace.css` 实际是共享工作区样式。
7. **遗留物**：
   - `web/design-preview.html` 与 `web/src/panel/pages/design-preview/` 无路由、无构建入口，且引用已不存在的 `@/theme/*`；
   - `web/dist` 已被 `.gitignore` 忽略，只是本地构建产物。
8. **组件化不齐**：应用商店 5 个页面手写 `f-workspace-heading`、`f-workspace-footer`，没有使用共享组件。
9. **证书链接与重定向不一致**：
   - 概览仍链 `/gateway/certificates`；
   - `/identity/certificate-issuers` 重定向到 `/certificates`，丢失“自动签发”标签页上下文；
   - 证书中心在顶级 `/certificates`，但语义上属于网关 TLS 资产。
10. **顶栏“全局搜索”实际是用户搜索**：固定跳 `/identity/users?search=`，不是真正的全局搜索。

## 5. 已确认的重构决策

2026-12-05 负责人已确认：

1. **连视觉方向一起重做**：不只迁移 IA，也替换现行视觉方向；需要按 `impeccable` 的 replacement world 流程重新选方向。
2. **面板全量 + 门户回归**：面板全部页面与共享组件重做；门户只做设计令牌与共享组件迁移，不改信息架构与任务流，最后做回归。
3. **一次性交付**：全部页面完成后统一本机验收，不做分批验收。

同时适用的项目约束：

- 不编写单元测试、集成测试、契约测试，不做测试框架；验收由负责人本机操作。
- 中英双语同源，默认简体中文；切换语言不改变结构。
- WCAG 2.1 AA；键盘全可用、可见焦点、对比度、表单标签/错误、减少动效。
- 桌面优先，响应式下探到 390px。
- 品牌 logo 为全白 SVG/PNG，不得重绘、改色或替换字体；若新方向使用浅色底，需要负责人提供深色变体，或保留深色承载面。
- 单文件约 250 行；一文件一主题；新增目录/分层需在文档登记。
- 后端 API 与权限名默认不改；Phase 6 以 UI 与收口为主，不新增业务功能。

## 6. 目标 IA 与路由建议（待讨论）

### 6.1 一级模块

| 一级模块 | 默认落点 | 二级页面 |
|---|---|---|
| 概览 | `/overview` | 总览（登录后首页） |
| 节点 | `/nodes` | 节点列表、任务、告警、Agent 更新 |
| 应用商店 | `/apps` | 应用目录、应用包详情、部署向导 |
| 部署 | `/deployments` | 部署列表、部署详情 |
| 网关 | `/gateway/registry` | 注册表、环境与实例、业务应用、接入规则、上游、证书中心、证书绑定、调用方、全局插件、插件包、原生资源、发布、配置偏差 |
| 身份 | `/identity/users` | 用户、用户组、角色、客户端、资源、Scope、签名密钥、身份设置 |
| 审计 | `/audit` | 安全审计、网关观测、实时大屏 |
| 全局项 | `/settings` | 平台设置（侧栏底部/账号菜单） |

建议采用**两级导航**：一级只放概览与六个模块，进入模块后显示该模块的二级导航；网关的 13 个页面在二级导航内再分「实例与发布 / 流量模型 / 策略与扩展 / TLS」四组。窄屏一级与二级都收进抽屉。

### 6.2 路由映射建议

| 现路由 | 新路由 | 说明 |
|---|---|---|
| `/overview` | `/overview` | 不变 |
| `/realtime` | `/audit/realtime` | 实时大屏归审计 |
| `/servers*` | `/nodes*` | 节点模块；`/servers/:serverId` → `/nodes/:nodeId`，tasks/alerts/agent-updates 保持后缀 |
| `/apps` | `/apps` | 应用商店目录 |
| `/apps/packages/:id` | `/apps/packages/:id` | 包详情 |
| `/apps/packages/:id/deploy` | `/apps/packages/:id/deploy` | 部署向导 |
| `/apps/deployments*` | `/deployments*` | 独立部署模块 |
| `/gateway/*` | `/gateway/*` | 保持不变 |
| `/certificates` | `/gateway/certificates` | 证书中心归网关模块 |
| `/identity/certificate-issuers` | `/gateway/certificates?tab=issuers` | 保留签发配置标签 |
| `/security-audit` | `/audit` | 安全审计 |
| `/gateway/observability` | `/audit/observability` | 网关观测归审计 |
| `/platform/settings` | `/settings` | 全局设置 |

旧路径全部保留客户端重定向（`Navigate replace`），避免书签失效；是否在后续版本移除另行决定。

### 6.3 归属建议

- **证书中心归网关模块**：证书是平台资产，但使用场景是网关 TLS 绑定；放在网关二级导航的 TLS 组，路由 `/gateway/certificates`。
- **实时大屏、网关观测归审计模块**：审计模块 = 安全审计 + 观测 + 实时大屏；三页各自保留现有权限（`audit.read`、`platform.read`、`gateway.read`），导航按权限显示。
- **概览为登录后首页**；**平台设置是全局项**，不占六模块之一。
- **后端实体与权限名不改**：`GatewayDeployment` 仍叫 `GatewayDeployment`，UI 显示“网关实例”；`servers.*` 权限保留，UI 文案改“节点”。

## 7. 重构范围

### 7.1 基础层

- 新壳层：一级模块导航 + 二级模块导航 + 顶栏面包屑 + 网关作用域选择器 + 账号/语言/设置入口；移动端抽屉。
- **路由元数据单一来源**：新增 `web/src/panel/routing.ts`（或 `navigation.ts`），定义 module/item/path/permission/label/breadcrumb/match；`App.tsx`、`Rail`、`TopBar`、`homePathFor` 从同一份数据派生，删除 `TopBar.titles` 与 `Rail` 的重复硬编码。
- 删除 `focusMode` 路径判断与 `shell-legacy-content`；所有面板页统一走聚焦壳层。
- 新设计系统：一套新令牌（替换 `--f-*` 与 `--bg/--ink` 双轨）；字体按新方向选择（本地打包，不走 CDN）；重建共享原语与页面模板。
- 权限入口修复：`PanelGate` 改为“任一可进入模块权限”；`homePathFor` 覆盖全部模块权限；`PERMISSIONS` 与 `permissionLabels` 补齐。
- 顶栏搜索：现状是用户搜索，迁移到用户页内或明确改名为“搜索用户”，不保留假全局搜索。

### 7.2 页面迁移（面板全量）

- 概览、登录、初始化、IdentityUnavailable、NoPanelAccess、Forbidden/404。
- 节点：列表、详情（6 页签）、任务、任务详情、告警、Agent 更新、Agent 更新任务。
- 应用商店：目录、包详情、部署向导。
- 部署：部署列表、部署详情（概览/修订/操作/容器）。
- 网关：注册表、环境与实例、业务应用、接入规则、上游、证书中心、证书绑定、调用方、全局插件、插件包、原生资源、发布、配置偏差。
- 身份：用户、用户组、角色、客户端、资源、Scope、签名密钥、身份设置。
- 审计：安全审计、网关观测、实时大屏。
- 平台设置、Setup、错误页。
- 门户：只替换令牌与共享组件，保持登录/MFA/通行密钥/选账号/同意/设备/注册/邀请/邮箱验证/账户自助的任务流；做回归。

### 7.3 清理

- 删除 `web/design-preview.html` + `web/src/panel/pages/design-preview/`。
- 删除 `shell-legacy-content`、`focusMode`、旧 `--bg/--ink/--font-ui` 别名（门户同步迁移后）、无用 CSS/组件/导入。
- 更新所有硬编码 `/servers`、`/apps/deployments`、`/certificates`、`/security-audit`、`/platform/settings` 链接与 `navigate()`。
- 后端：删除 `Cardo.GatewayControl.csproj` 中已不被网关使用的 `Certes`、`AlibabaCloud.SDK.Alidns20150109`、`DnsClient`；不删除 EF 历史迁移；`/api/control/audit`、`/api/control/route-policies`、`/api/control/gateway/probe` 先标记弃用，不动外部契约。
- 文档：新增 `docs/重构-Phase6-UI与收口契约.md`；重写 `docs/UI重构方案.md`、`DESIGN.md`、`.impeccable/design.json`、`.impeccable/surfaces/*`；更新 `docs/开发计划.md`、`docs/平台架构.md` §13、`docs/README.md`（补 ADR-0051）、`PRODUCT.md`、`GLOSSARY.md`、`docs/本机环境.md`。
- 新增 `tools/refactor-phase6-accept.ps1`：build/health/关键 API/路由冒烟 + 旧路径重定向检查；不写测试框架。

### 7.4 非目标

- 不改后端业务逻辑、数据库 schema、API 契约与权限名（除非发现编译级死引用）。
- 不改门户的信息架构与任务流。
- 不引入新的前端框架、组件库或状态库。
- 不做自动化测试框架；不做生产部署变更。
- 不重绘 logo，不改变品牌资产。

## 8. 设计流程（按 `impeccable`）

这是 replacement world（替换视觉方向），不是 refinement：

1. **方向探索**：从平台操作者的文化世界列出 7 个具体视觉系统（制图、档案、图表、账簿、印刷等；排除“终端/控制面板”这类工具戏服），每个给出世界、材料、字体、签名特征与首屏体验。
2. **随机分配**：运行 `impeccable concept-seed --scope direction --mode operate`，由脚本分配要构建的方向并发放 challenger；不是由我先选一个“好看的”。
3. **决策页**：按 Operate 模式走 code-led，卡片使用首屏 HTML 草图（不生成图片 comp）；负责人在决策页锁定一个方向。
4. **方向契约**：把选定方向写入 `.impeccable/surfaces/phase6-panel-shell.md` 的 Direction contract（THESIS / OWN-WORLD / STORY / FIRST VIEWPORT / FORM / FINISH）。
5. **构建**：按方向契约重建令牌、壳层与全部页面；Operate 面以精准、克制、可扫读为准则，不把“操作台”做成装饰性仪表盘。
6. **完成评审**：`impeccable detect --json` + `impeccable-finish-reviewer`；通过后用 documenter 生成新的 `DESIGN.md` 与 `.impeccable/design.json`。
7. **约束**：方向未锁定前不写页面代码；白 logo 只出现在深色品牌承载面；若方向使用浅色底，需要负责人提供深色 logo 变体。

## 9. 验收标准

- `npm run build`（`tsc --noEmit` + panel + portal）通过；后端若有改动，`dotnet build --disable-build-servers` 通过。
- `tools/dev-start.ps1 -Fast -Restart` 起本机环境，逐模块走页面清单。
- 三条端到端路径：
  1. 管理员邀请用户 → 分配组/角色 → 查看会话 → 撤销会话。
  2. 管理员创建上游 → 接入规则（Cardo/API Key）→ 发布 → 查看发布步骤 → 回滚/漂移。
  3. 门户用户登录 → 选择账号 → 同意授权 → 设备激活 → 账户自助。
- 视觉：1440/1280/1024/900/390 截图；无页面级横向滚动；键盘/焦点/对比度/减少动效；关键状态（loading/empty/error/permission/disabled）齐全。
- 中英切换不溢出、不改变结构；旧 URL 全部正确重定向。
- 门户回归：登录、MFA、通行密钥、选账号、同意、设备激活、注册、邀请、邮箱验证、账户自助。
- 不写自动化测试；全量验收由负责人本机操作。

## 10. 需要讨论/拍板的问题

1. **导航形态**：两级导航（一级模块 rail + 二级模块内导航）是否优于单列分组侧栏？网关 13 项是否继续放在同一级？
2. **路由改名**：`/servers → /nodes`、`/apps/deployments → /deployments`、`/certificates → /gateway/certificates`、`/security-audit → /audit`、`/platform/settings → /settings` 是否值得？旧 URL 重定向保留多久？
3. **后端命名**：UI 改叫“节点”，但 API/权限仍是 `servers.*`；这个不一致是否可以接受，还是要在后续阶段统一？
4. **证书中心归属**：放网关模块，还是保留为平台级资产（一级项/设置内）？
5. **审计模块范围**：安全审计 + 网关观测 + 实时大屏是否同属“审计”？观测页当前权限是 `platform.read`，是否改为 `gateway.read` 或独立权限？
6. **一次性交付的风险**：全量页面 + 新视觉方向一次验收，是否需要至少一个内部回滚点/可运行的中间提交？如何定义“完成”？
7. **新视觉方向**：在 Operate 约束下，如何避免落入“终端/控制面板/仪表盘”的类别默认？候选世界应覆盖哪些材料家族？
8. **白 logo 与浅色底**：是坚持深色品牌承载面，还是由负责人提供深色 logo 变体？
9. **旧代码清理边界**：`/api/control/audit`、`/api/control/route-policies`、`/api/control/gateway/probe` 是否确认无外部消费者后删除？`Cardo.ControlPanel` 是否在 Phase 6 改名/拆分？
10. **门户范围**：只做令牌迁移是否足够，还是门户也需要跟随新视觉方向做完整视觉重做？

## 附录 A：关键文件

- 路由：`web/src/panel/App.tsx`
- 壳层：`web/src/panel/components/shell/AppShell.tsx`、`Rail.tsx`、`TopBar.tsx`、`ShellFrame.tsx`
- 设计令牌：`web/src/shared/theme/tokens.css`、`global.css`、`focus.css`
- 共享组件：`web/src/shared/components/ui/*`、`layout/FocusWorkspace.tsx`、`focus/FocusTask.tsx`
- 权限：`web/src/shared/lib/permissions.ts`、`permissionLabels.ts`
- 方向契约：`.impeccable/surfaces/*.md`
- 设计文档：`docs/UI重构方案.md`、`DESIGN.md`、`.impeccable/design.json`
- 目标架构：`docs/平台架构.md` §13、`docs/开发计划.md`
- 验收脚本：`tools/refactor-phase1..5-accept.ps1`、`tools/refactor-certificates-accept.ps1`、`tools/realtime-map-accept.ps1`
- 本机启动：`tools/dev-start.ps1 -Fast -Restart`

## 附录 B：权限缺口速查

> 2026-12-05 追加确认：负责人已选定「瑞士信号（日间默认）+ 精密海图（夜间）」双极方向，页面标题 18px、标准控件 32px；页面级排版与动效见 [Phase 6 页面细节设计规范](Phase6-页面细节设计规范.md)。

| 位置 | 现状 | 影响 |
|---|---|---|
| `PanelGate` | 不含 `apps.read`、`certificates.read` | 仅有应用商店或证书权限的用户无法进入面板 |
| `homePathFor` | 未覆盖 `audit.read`、`apps.read`、`certificates.read`、`roles.read`、`clients.read`、`resources.read`、`signing_keys.read`、`platform.settings.read` | 通过 gate 后可能被送回 `/login` |
| `PERMISSIONS` / `permissionLabels` | 未收录 `audit.read`、`certificates.*` | 权限标签缺失、常量无法复用 |
| `AppShell.focusMode` | 硬编码路径，漏 `/servers*`、`/security-audit`、`/platform/settings`、`/gateway/observability` | 这些页面继承旧字体/颜色，壳层行为不一致 |
| `TopBar.titles` | 与 `Rail` 各自维护 | `/servers*` 面包屑缺失，路由改名后容易漂移 |
| `Rail` | 5 组硬编码，网关 13 项 | 与目标六模块 IA 不一致 |
