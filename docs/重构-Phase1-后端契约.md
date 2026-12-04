# Phase 1 后端契约：IdP 独立服务

> 状态：2026-12-04 已验收，`tools/refactor-phase1-accept.ps1` 本机通过。前端拆分见[Phase 1b 前端契约](重构-Phase1b-前端契约.md)。
> 目标架构见[平台架构](平台架构.md)与 [ADR-0045](adr/0045-infrastructure-platform-and-three-plane-architecture.md)。

## 1. 范围

**本轮交付**

- IdP 从 `Cardo.Host` 拆出，独立进程、独立数据库、独立端口、独立 origin。
- 面板（Control Plane）改为 IdP 的 OIDC 客户端，Host 作为 BFF 持有 opaque access token 与面板会话。
- 身份设置、身份审计迁入 IdP 库；平台设置、平台审计留在 Control Plane 库。
- 内部 API：IdP 初始化、审计查询；OIDC 标准 introspection。
- Control Plane 本地 break-glass 管理员。
- IdentityEdge 过渡期指向 IdP 库，保持网关 `bearer` 路由可用；Phase 2 由 `cardo-auth` 取代。

**本轮不做**

- 前端页面、路由、视觉与门户拆分；现有 `web/` 不改动，前端在后端完备后单独确认。
- Redis 令牌映射与 `cardo-auth`（Phase 2）。
- 身份数据迁移；`cardo_idp` 为全新库，初始化向导重建管理员。

## 2. 运行时与端口

| 进程 | 开发地址 | 生产 | 说明 |
|---|---|---|---|
| Control Plane（Host） | `http://localhost:5080` | `https://console.example.com` | 面板、控制面 API、BFF、静态前端 |
| Cardo IdP | `http://localhost:5081` | `https://idp.example.com` | OIDC、门户、账户、身份管理、内部 API |
| IdentityEdge（过渡） | `http://127.0.0.1:5082`（容器内 5081） | 内网 | 旧 `forward-auth`，Phase 2 移除 |
| Agent 入口 | `https://127.0.0.1:5443` | 内网/专线 | gRPC/mTLS |

- IdP 与 Control Plane 是不同 origin，Cookie 不互相发送；面板不再读取 IdP 会话 Cookie。
- IdP 的 `issuer` 必须等于 IdP 对外 origin；面板的 `redirect_uri` 使用 Control Plane origin。
- 生产环境 IdP 至少双实例，前置 LB；Control Plane 单活 + 数据库租约（后续阶段）。

## 3. 数据库与 Schema

| 数据库 | 连接键 | Schema | 写入方 |
|---|---|---|---|
| `cardo` | `ConnectionStrings:Default` | `control`、`gateway`、`server`、`platform` | Control Plane |
| `cardo_idp` | `ConnectionStrings:Idp` | `identity`、`oidc`、`idp` | IdP |

- `identity`/`oidc`：用户、凭据、Passkey、会话、客户端、资源、Scope、同意、签名密钥、授权码、令牌、设备码。
- `idp.settings`：IdP 自有设置（品牌名、SMTP、安全策略、OIDC 生命周期、初始化标记）。
- `idp.audit_events`：身份与登录审计。
- `control.panel_sessions`：面板 BFF 会话与加密令牌。
- `control.break_glass_credentials`：本地 break-glass 口令哈希（单行）。
- Control 库不再写入 `identity`/`oidc`；旧表由控制面迁移删除。IdP 不读 Control 库。

**迁移策略**

- `IdpDbContext` 生成 `IdpInitial`，包含 EF 映射表与 Dapper 独占表（sessions、authorization_requests、authorization_codes、access_tokens、refresh_tokens、device_codes）。
- `CardoDbContext` 移除身份/oidc 映射，新增 `DropLegacyIdentityTables` 迁移，删除 `cardo` 中的 `identity`/`oidc` schema。
- 不做身份数据复制；部署与开发环境均从空 `cardo_idp` 开始，走初始化向导。

## 4. IdP 服务

### 4.1 配置

| 键 | 说明 |
|---|---|
| `ConnectionStrings:Idp` | IdP 库连接串 |
| `Idp:ListenAddress` / `Idp:ListenPort` | 默认 `127.0.0.1:5081` |
| `Idp:Issuer` | 对外 origin，必须与浏览器访问地址一致 |
| `Idp:InternalApi:Token` | Host → IdP 内部 API 服务令牌 |
| `Idp:Panel:ClientId` / `ClientSecret` | 面板 OIDC 客户端，两道进程读取同一配置 |
| `Idp:Panel:RedirectUri` / `PostLogoutRedirectUri` | 面板回调地址 |
| `DataProtection:*` | 与 Control Plane 共享密钥环，用于解密签名私钥/TOTP/Passkey 相关密文 |

### 4.2 OIDC 端点（IdP origin）

现有端点保持不变：`/.well-known/openid-configuration`、`/.well-known/oauth-authorization-server`、`/connect/authorize`、`/connect/token`、`/connect/jwks`、`/connect/revocation`、`/connect/device_authorization`、`/api/oidc/*`、`/api/auth/*`、`/api/account/*`。

新增：

| 端点 | 说明 |
|---|---|
| `POST /connect/introspect` | RFC 7662；客户端认证（面板 client_secret）；返回 `active`、`sub`、`client_id`、`scope`、`exp`、`auth_time`、`amr`、`roles`、`permissions`、`elevated_at` |
| `POST /api/internal/setup/complete` | 服务令牌；仅未初始化时可用；创建管理员、内置角色、面板客户端、签名密钥、IdP 设置 |
| `GET /api/internal/setup/status` | 服务令牌；返回 IdP 初始化状态与数据库状态 |
| `GET /api/internal/audit/logs` | 服务令牌；联邦审计信封、游标分页、`coverage=complete` |

### 4.3 认证方案

| 方案 | 用途 |
|---|---|
| 会话 Cookie | 门户、账户页、IdP 自己的浏览器请求 |
| `IdpAccessToken` Bearer | 面板 BFF 转发用户 opaque access token 调 `/api/identity/*`、`/api/account/*`；管理 API 额外要求 scope `cardo.panel`，并按用户权限授权 |
| 内部服务令牌 | 仅 `/api/internal/*`；校验 `Authorization: Bearer <Idp:InternalApi:Token>`，只允许回环/私网 |

- 管理 API 的权限判断仍用 `PermissionService`；BFF 不伪造权限。
- 所有写操作沿用现有敏感操作等级；Step-up 由 IdP 校验，BFF 只转发。
- 审计写入 `idp.audit_events`；查询经内部 API。

### 4.4 面板 OIDC 客户端

- `client_id = cardo-control-plane`，confidential，authorization code + PKCE（S256）。
- scopes：`openid profile email cardo.panel`。
- access token 为 opaque，`aud = issuer`；refresh token 开启轮换。
- 客户端在 IdP 初始化时按 `Idp:Panel:*` 配置创建；密钥只存在配置与环境变量中。

## 5. Control Plane（面板）

### 5.1 面板登录与 BFF 会话

```text
Browser → Host GET /auth/login?returnUrl=...
        → 302 IdP /connect/authorize（state + nonce + PKCE）
IdP     → 登录/同意（IdP origin）
        → 302 Host /auth/callback?code&state
Host    → POST IdP /connect/token（client_secret + PKCE）
        → 写 control.panel_sessions（access/refresh token 加密）
        → Set-Cookie cardo_panel（opaque sid）
        → 302 returnUrl
```

- 面板会话 Cookie：`HttpOnly`、`Secure`、`SameSite=Lax`、`Path=/`；值只含随机 sid。
- `control.panel_sessions`：`sid`、`user_id`、`user_name`、`display_name`、`email`、`access_token_protected`、`refresh_token_protected`、`access_token_expires_at`、`refresh_token_expires_at`、`scope`、`auth_time`、`elevated_at`、`amr`、`created_at`、`last_seen_at`、`expires_at`、`absolute_expires_at`、`revoked_at`。
- 请求认证：读会话 → 令牌临近过期则刷新 → 调 IdP `/connect/introspect` 取权限（短缓存 30 秒）→ 组装 Claims。
- IdP 不可用：面板 API 返回 `503 temporarily_unavailable`，不清 Cookie；IdP 恢复后自动继续。
- 退出：撤销面板会话，清 Cookie，302 到 IdP `/connect/endsession`（带 `id_token_hint` 与 `post_logout_redirect_uri`）。

### 5.2 面板 BFF 端点

| 端点 | 说明 |
|---|---|
| `GET /auth/login` | 生成 state/nonce/PKCE，302 到 IdP |
| `GET /auth/callback` | 换码、验证 ID Token、创建面板会话 |
| `POST /auth/logout` | 撤销面板会话并跳转 IdP 结束会话 |
| `POST /auth/break-glass` | 本地口令登录，创建短时 `platform.admin` 面板会话 |
| `GET /api/panel/session` | 当前用户、权限、MFA/Step-up 状态、IdP 可达性 |
| `GET /api/panel/config` | 面板公开配置（IdP origin、break-glass 是否启用） |
| `/api/identity/{**path}` | 转发 IdP 管理 API，携带用户 access token |
| `/api/account/{**path}` | 转发 IdP 账户 API，供敏感操作 Step-up 与 MFA 绑定使用 |
| `/api/setup/*` | 初始化编排：控制面设置 + IdP 内部初始化 |

- `/api/identity/*`、`/api/account/*` 只要求面板已认证；IdP 再按用户权限/敏感等级授权。
- 现有控制面、网关、服务器 API 路径不变，认证方案改为面板会话或 IdP access token。

### 5.3 Break-glass

- `control.break_glass_credentials` 单行：`password_hash`（Argon2id）、`enabled`、`updated_at`、`updated_by`。
- 安装/初始化时生成随机口令：开发写入 `deploy/secrets/dev.env`；生产只打印一次。
- `POST /auth/break-glass` 成功后创建 30 分钟面板会话，权限固定 `platform.admin`，`auth_method=break_glass`，写控制面审计。
- CLI 提供 `break-glass rotate|disable|enable`，直接写控制面库；不依赖 IdP。

### 5.4 Setup 编排

1. `GET /api/setup/status`：控制面初始化标记 + IdP `/api/internal/setup/status`。
2. `POST /api/setup/complete`：
   - 校验平台名、Control Plane 公开地址、管理员账号、SMTP（可选）。
   - 调 IdP `/api/internal/setup/complete`：创建管理员、内置角色、签名密钥、面板客户端、IdP 设置（品牌名、SMTP、安全与 OIDC 默认值）。
   - 写控制面 `platform.platform_settings`：平台名、公开地址、初始化时间、告警 SMTP。
   - 任一步失败可重试；IdP 已初始化时跳过创建，只补写控制面设置。
3. 完成后面板跳转 `/auth/login`。

## 6. 设置与审计归属

| 数据 | 归属 | 存储 | 管理接口 |
|---|---|---|---|
| 品牌名、SMTP（身份邮件）、注册/密码/MFA/锁定/会话/OIDC 生命周期 | IdP | `idp.settings` | `/api/identity/settings/security`、`/oidc`、`/email` |
| 平台名、Control Plane 公开地址、SMTP（告警）、证书提醒 | Control Plane | `platform.platform_settings` | `/api/control/settings` |
| 身份与登录审计 | IdP | `idp.audit_events` | 内部审计 API |
| 控制面/网关/服务器审计 | Control Plane | `platform.audit_events` | `/api/control/audit-events` |

- `issuer` 是 IdP 部署配置（`Idp:Issuer`），不在运行时设置中修改；改变 origin 必须同时改部署配置与面板回调。
- 品牌名在两边各存一份，初始化时写同一值；后续各自可改，邮件与 WebAuthn 使用 IdP 的值。
- SMTP 两边各一份：IdP 发邀请/验证/重置邮件；Control Plane 发证书与告警邮件；运行时互不依赖。

## 7. IdentityEdge 过渡（历史）

> 2026-12-04 Phase 2 更新：IdentityEdge 已删除；`bearer` 路由改由 `cardo-auth` + Redis + IdP resolve 承担。本节只保留 Phase 1 的过渡记录。

- IdentityEdge 当时保留 `forward-auth`，但数据源改为 IdP 库（`ConnectionStrings:Idp` + `IdpDbContext`）。
- 路由策略仍读控制面库 `gateway.route_policies`（独立连接）；Phase 2 由 `cardo-auth` + 路由内联策略取代后删除。
- 这是明确的过渡组件，不是目标架构的一部分；Phase 2 验收时移除。

## 8. 配置键总表

| 键 | 进程 | 说明 |
|---|---|---|
| `ConnectionStrings:Default` | Host | 控制面库 |
| `ConnectionStrings:Idp` | IdP / Host | 身份库 |
| `Idp:Issuer` | IdP / Host | IdP 对外 origin |
| `Idp:ListenAddress` / `Idp:ListenPort` | IdP | 监听 |
| `Idp:InternalApi:Token` | IdP / Host | 内部 API 服务令牌 |
| `Idp:Panel:ClientId` / `ClientSecret` / `RedirectUri` / `PostLogoutRedirectUri` | IdP / Host | 面板 OIDC 客户端 |
| `Panel:SessionHours` / `Panel:BreakGlassMinutes` | Host | 面板会话与 break-glass 时长 |
| `DataProtection:KeysPath` / `CertificatePath` / `CertificatePassword` | 两个进程 | 共享密钥环 |

## 9. 验收（后端）

用脚本/HTTP 完成，不要求前端页面：

1. `tools/dev-start.ps1` 起 PostgreSQL、Control Plane、IdP、IdentityEdge、APISIX/etcd；两个库迁移成功。
2. `GET /health`（5080、5081）健康；`IdP /.well-known/openid-configuration` 的 `issuer` 为 5081。
3. 初始化向导：`POST /api/setup/complete` 创建管理员；重复调用幂等。
4. OIDC 授权码 + PKCE：脚本登录取得 code，换 token，`/connect/introspect` 返回用户、权限、`elevated_at`。
5. 面板 BFF：`/auth/login` → 模拟登录 → `/auth/callback` → `cardo_panel` Cookie → `/api/panel/session` 返回用户与权限。
6. 身份管理代理：带面板 Cookie 调 `/api/identity/users` 成功；无权限用户 403；IdP 记录操作者审计。
7. Break-glass：`POST /auth/break-glass` 成功，30 分钟内可访问控制面；错误口令 401；审计有记录。
8. IdP 停止：面板 API 返回 503 且不清 Cookie；IdP 恢复后会话继续。
9. 数据边界：`cardo` 无 `identity`/`oidc` schema；`cardo_idp` 无 `control`/`gateway`/`server` 表。
10. 网关 `bearer` 路由在 IdentityEdge 指向 IdP 库后仍可用（Phase 2 前的过渡验收）。
11. `dotnet build Cardo.slnx` 0 警告 0 错误。

## 10. 前端阶段待确认（本轮不做）

- 面板与门户的代码拆分、路由与构建入口。
- IdP 门户（登录/同意/设备/注册/邀请/账户）的页面归属与复用方式。
- 面板登录页、Step-up 交互、break-glass 入口的界面形态。
- 身份管理页面经 BFF 的加载/错误/权限提示。
- 设计系统与中英文文案的迁移范围。
