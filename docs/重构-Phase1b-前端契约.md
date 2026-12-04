# Phase 1b 前端契约：面板与门户拆分

> 状态：2026-12-04 已验收，`tools/refactor-phase1b-accept.ps1` 与浏览器手工验收通过。本文件是 Phase 1b 前端的实现与验收口径；后端契约见[重构-Phase1-后端契约](重构-Phase1-后端契约.md)，目标架构见[平台架构](平台架构.md)与 [ADR-0045](adr/0045-infrastructure-platform-and-three-plane-architecture.md)。
> 视觉方向沿用已确认的「聚焦操作」，本轮不重做视觉世界。

## 1. 决策与范围

已确认的四个决策：

| 决策 | 选择 |
|---|---|
| 代码/构建 | 单仓库双入口，共享组件、类型、i18n 与主题 |
| 面板登录 | 显式入口页 + 本地紧急登录；不自动跳转 |
| 设置 | 拆成「平台设置」与「身份设置」两页 |
| 账户页 | 迁到 IdP 门户，面板只外链 |

**本轮交付**

- `web/` 拆为 panel 与 portal 两个构建入口，分别由 Control Plane 与 IdP 托管。
- 面板改用 `/api/panel/session`、`/auth/login`、`/auth/callback`、`/auth/logout`、`/auth/break-glass`。
- 门户（登录、MFA/通行密钥、选账号、同意、设备、注册、邀请、邮箱验证、账户自助）由 IdP 在 5081 托管。
- 平台设置读 `/api/control/settings`；身份品牌/邮件/安全/OIDC 读 `/api/identity/settings/*`。
- 初始化状态对齐 `controlInitialized` / `idpInitialized` / `idpReachable`。
- 面板 Step-up 保留现有弹层（密码/TOTP/恢复码）；通行密钥 Step-up 由 IdP 门户承接。
- 本机构建、发布、开发脚本与验收脚本。

**本轮不做**

- 节点/应用商店/部署的新信息架构；后端能力未就绪，不铺空导航。
- 视觉方向重做、网关/服务器/身份管理页面改写。
- Phase 2 Redis 令牌热路径与 `cardo-auth`。
- 身份数据迁移、旧 URL 兼容跳转。

## 2. 目录与构建

```text
web/
  panel/
    index.html               # 面板入口
    main.tsx
  portal/
    index.html               # 门户入口
    main.tsx
  src/
    api/                     # 共享 http/types + 面板 API
    portal/
      App.tsx
      api/                   # auth/oidc/portal
      components/            # Guards
      hooks/session.tsx
      pages/                 # login/consent/device/account/...
    components/              # 共享 UI、品牌、布局、FocusTask、面板 shell
    hooks/                   # 面板 session、step-up、deploymentScope
    pages/                   # 面板页面
    i18n/ lib/ theme/        # 共享
  vite.panel.config.ts
  vite.portal.config.ts
```

- `vite.panel.config.ts`：`root=panel`，`outDir=../dist/panel`，代理 `/api`、`/auth` 到 5080。
- `vite.portal.config.ts`：`root=portal`，`outDir=../dist/portal`，代理 `/api`、`/connect`、`/.well-known` 到 5081。
- `npm run build` 先 `tsc --noEmit`，再分别构建 panel 与 portal；`dev:panel` / `dev:portal` 用于界面热更新。
- Control Plane 默认读取 `web/dist/panel`；IdP 默认读取 `web/dist/portal`；`dotnet publish` 各自只打包自己的入口。
- 本机验收使用 5080/5081 的构建产物；Vite dev server 只用于界面调试。

## 3. 认证与会话

### 3.1 面板

```text
浏览器 /login
  → /auth/login?returnUrl=...        （Host BFF）
  → IdP /connect/authorize           （独立 origin）
  → IdP 登录 / MFA / 同意
  → /auth/callback                   （Host BFF 换码、验 ID Token）
  → Set-Cookie cardo.panel           （只含随机 sid）
  → returnUrl
```

- 面板前端只读 `/api/panel/session`，拿 `userId`、`userName`、`displayName`、`email`、`permissions`、`roles`、`authTime`、`elevatedAt`、`breakGlass`、`idpIssuer`。
- access/refresh/id token 只以 Data Protection 加密形式存 `control.panel_sessions`；浏览器不接触令牌。
- 401：跳 `/login?returnUrl=...&expired=1`，保留服务端会话判断，不自行清 Cookie。
- IdP 不可用：面板 API 返回 503，保留 Cookie，界面显示「身份服务暂不可用」；恢复后继续。
- 文档路由（`/login`、`/setup`、面板 SPA 深链接）不触发服务端会话校验；只有 `/api/*`（`/api/setup`、`/api/public` 除外）校验面板会话。
- IdP 请求 5 秒超时统一转 503 `idp_unavailable`，避免页面卡在加载态。
- 退出：`POST /auth/logout` 返回 `endSessionUrl`，整页跳 IdP 结束会话，再回 `/login`。
- 切换账号：`/auth/login?switch=1` 让 IdP 执行 `prompt=select_account`，回调后替换面板会话。
- 紧急登录：`POST /auth/break-glass`，只校验本地 Argon2id 口令；会话带 `breakGlass=true`，不能调用身份服务。

### 3.2 面板 Step-up

- 现有弹层保留：密码 / TOTP / 恢复码经 BFF `/api/account/step-up*` 完成，成功后刷新 observation 并重试原请求。
- 通行密钥不在面板弹层提供：WebAuthn RP ID 与允许 origin 属于 IdP origin。
- 仅有通行密钥的账号：提示前往 IdP 门户，或走 `/auth/login?stepUp=1` 整页重认证。
- `mfa_enrollment_required` 在面板内只提供 TOTP 绑定；通行密钥绑定在门户账户安全页完成。
- 为支撑以上链路，IdP access token 认证必须补 `sid`、`elevated_at`、`elevated_method`、`amr` 声明，并允许带 `cardo.panel` scope 的令牌访问账户凭据端点。

### 3.3 门户

- 门户由 IdP 直接托管，继续使用 `/api/auth/me`、`/api/auth/*`、`/api/account/*`、`/api/oidc/*`。
- 登录成功：有 `returnUrl` 回授权请求，否则去 `/account/profile`。
- 账户页提供退出登录；不再显示「返回控制台」。
- 未初始化：显示「身份服务尚未初始化，请由管理员在控制面完成初始化」，不跳转到控制面。

## 4. 路由与页面归属

| 路径 | 归属 | 数据源 |
|---|---|---|
| `/setup` | 面板 | `/api/setup/*` |
| `/login` | 面板 | `/api/panel/session`、`/auth/*`、`/api/public/panel-config` |
| `/overview`、`/servers/*`、`/gateway/*` | 面板 | 现有控制面 API |
| `/identity/*` | 面板 | BFF `/api/identity/*` |
| `/platform/settings` | 面板 | `/api/control/settings` |
| `/login`、`/select-account`、`/consent`、`/device` | 门户 | IdP `/api/auth/*`、`/api/oidc/*` |
| `/register`、`/verify-email*`、`/invite/:token` | 门户 | IdP `/api/auth/*` |
| `/account/profile|security|sessions|authorizations` | 门户 | IdP `/api/account/*` |

面板移除：`/register`、`/verify-email`、`/invite`、`/select-account`、`/consent`、`/device`、`/account/*`，以及本地密码登录表单。

## 5. 设置与初始化

| 页面 | 数据源 | 内容 |
|---|---|---|
| 面板「平台设置」 | `/api/control/settings` | 平台名、公开地址、告警 SMTP、证书提醒、控制面初始化时间 |
| 面板「身份设置」 | `/api/identity/settings/branding|security|oidc|info` | 身份品牌名、身份邮件 SMTP、安全策略、OIDC、IdP 信息 |
| 面板初始化 | `/api/setup/status|test-database|complete` | `controlInitialized` / `idpInitialized` / `idpReachable` |

- 身份品牌名只影响登录页、邮件与门户显示，与控制面平台名是两处设置，界面必须标注。
- 初始化第一步改用 `/api/setup/test-database` 的实时结果；完成页跳 `/login`。
- 身份信息面板的地址字段使用 `issuer`，不再使用旧的 `publicBaseUrl`。

## 6. 后端补充

为支撑 Phase 1b，补充以下后端能力；无数据库迁移，不改标准 OIDC 端点语义：

1. IdP 托管门户静态文件：`Web:PortalDistPath`、静态文件、SPA fallback、`/api` JSON 404、发布复制 `dist/portal`。
2. Control Plane 默认前端目录改为 `web/dist/panel`，发布只带 panel。
3. IdP access token 认证补会话声明（`sid`、`elevated_at`、`elevated_method`、`amr`）与 `cardo.panel` 标记；账户凭据端点接受「IdP 会话或面板令牌」。
4. `/auth/login?switch=1` 映射为 IdP `prompt=select_account`；已有会话时也不直接回跳。
5. `/auth/login` 先探测 IdP `/health`；不可用回 `/login?error=idp_unavailable`，不把用户带进浏览器错误页。

## 7. 界面与交互

- 面板登录页：品牌、任务标题、说明、单一主操作；「IdP 不可用？」折叠区承载紧急登录；错误与过期提示留在页内。
- 登录主操作是顶层链接而不是表单：CSP `form-action 'self'` 会拦截表单 302 到 IdP origin。
- 紧急登录会话显示常驻提示条，隐藏身份导航、搜索、身份概览与账户外链；仅保留控制面本地操作。
- 面板壳：紧急登录常驻提示条；IdP 不可用提示条；头像菜单只保留账户外链、切换账号、退出。
- 设置两页：使用现有 `WorkspaceSection` 分组，并标注「控制面 / 身份服务」数据来源。
- 门户：现有登录/同意/账户页面结构不变，只修返回路径与退出。
- 响应式：1024/900/390 无横向溢出；折叠区键盘可达；焦点环不丢失。

## 8. 验收

**构建**

- `npm run build`：类型检查与两个入口构建通过。
- `dotnet build`：0 warning / 0 error。

**HTTP 验收**

- `tools/refactor-phase1b-accept.ps1`：静态入口归属、`/api/auth/me` 在面板 404、`/api/panel/session` 在 IdP 404、OIDC 全链路、BFF 身份页、平台/身份设置、break-glass。
- `/login` 在 5080 返回 panel HTML，在 5081 返回 portal HTML；两个入口的 `<meta name="cardo-surface">` 分别为 `panel` / `portal`。

**浏览器手工验收**

- 面板：IdP 登录 → 同意 → 面板；退出；切换账号；设置保存触发 Step-up；紧急登录。
- 门户：直接登录、账户四页、同意、设备、注册/邀请/验证邮件。
- IdP 停机：面板 API 503、Cookie 不清、紧急登录可用；IdP 恢复后正常继续。
- 1024/900/390；键盘走完登录与设置表单；浏览器无令牌存储、无控制台错误。

## 9. 明确不做与已知限制

- 不新增节点/应用商店导航，避免空入口。
- 面板不提供通行密钥 Step-up/绑定；仅通行密钥账号走整页重认证或门户。
- 紧急登录会话没有 access token，身份管理页返回 `break_glass_no_token`；界面提示「仅控制面本地操作」。
- 旧面板门户 URL 不保留兼容跳转；门户页面只在 5081。
