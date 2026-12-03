# MFA 设计（MFA-1 / MFA-2）

> 状态：已确认（2026-12-02）；MFA-1 已实施（2026-12-03，见 §14），待验收。本文是 Cardo 多因素认证范围、策略矩阵、缺陷修复与验收的唯一权威。
> 关联：[M3-设计](M3-设计.md)、[OIDC安全边界](OIDC安全边界.md)、[ADR-0004](adr/0004-session-lifetime-and-step-up.md)、[ADR-0043](adr/0043-mfa-policy-matrix-and-token-recheck.md)。

## 1. 范围

### 1.1 MFA-1（本文实施范围）

- 修复 H1–H6（第 7 节）。
- 恢复码：首次绑定强制生成 10 个一次性码。
- Passkey 作为**密码之后的第二因素**；登录期支持 TOTP 与 Passkey 两种绑定。
- `optional` 策略下「已绑定即必须验证」。
- 持久化的账号级 MFA 失败计数与锁定。
- WebAuthn `UV=required` 才算满足 MFA。
- 策略变更影响分析与自锁防护。
- CLI break-glass 与 CLI `--force`。

### 1.2 MFA-2（设计预留，不排期）

- 设备信任 / 记住设备。
- 按角色/组强制 MFA。
- OIDC `acr_values` 与 `acr` 声明。
- 多实例共享挑战、ceremony 与 Data Protection 密钥环。

### 1.3 原则

- 所有人类账号适用；API 密钥、`client_credentials`、Agent mTLS 证书豁免（无用户上下文）。
- 不允许用户完全关闭 MFA，只能换因子（Q4）。
- 敏感操作 step-up 窗口 15 分钟（可配 1–60）。
- 任何会造成用户锁死的操作在源头直接拒绝（第 9 节）。

## 2. 当前实际能力与目标差距

| 能力 | 当前 | 目标 |
|---|---|---|
| TOTP 登录第二因素 | 有 | 保留，补账号级锁定 |
| Passkey 主登录 | 有 | 保留 |
| Passkey 作为第二因素 | **无** | MFA-1 新增 |
| 登录期强制绑定 | **仅 TOTP** | TOTP + Passkey |
| 恢复码 | **无** | 10 个一次性 |
| `optional` 已绑定即验证 | **无** | MFA-1 |
| 设备信任 | 无 | MFA-2 |
| 按角色策略 | 无 | MFA-2 |
| `acr_values` | 拒绝 | MFA-2 |
| refresh/authcode 复核 MFA | **无** | MFA-1 |
| WebAuthn UV | `Preferred` | `required` |

## 3. 有效性判定

### 3.1 生效要求

```text
policy == disabled            → 不要求（用户级 true 休眠）
policy == required            → 要求（用户级 false 非法，Q40）
policy == optional            → 用户有可用因子则要求；否则不要求
```

- `User.MfaRequired` 只允许 `null` 或 `true`；`false` 在 `required`/`optional` 下拒绝保存（`400 validation_failed`），在 `disabled` 下等价 `null`。
- 「可用因子」= 已绑定且平台启用：TOTP（`TotpEnabled`）或 Passkey（`PasskeyEnabled` 且至少一把 UV=required）。
- `PasskeySatisfiesMfa=false` 时，Passkey 只作主登录，不算满足 MFA。

### 3.2 策略矩阵

| 策略 | 用户因子 | 密码登录 | Passkey 登录 | 说明 |
|---|---|---|---|---|
| `disabled` | 任意 | 直接发会话 `pwd` | 直接发会话 `fido` | 因子休眠；关因子不锁人 |
| `optional` | 无 | 直接发会话 `pwd` | 直接发会话 `fido` | 纯密码 |
| `optional` | TOTP | 要求 TOTP | 要求 TOTP 或改用 Passkey | 已绑定即必须验证 |
| `optional` | Passkey（UV） | 要求 Passkey 第二因素 | 直接发会话 `fido` | — |
| `optional` | TOTP + Passkey | 任选其一 | 直接发会话 `fido` | — |
| `required` | 无 | 进入绑定（TOTP/Passkey 任选） | 进入绑定 | 不得出现无绑定路径 |
| `required` | TOTP | 要求 TOTP 或 Passkey | 直接发会话 `fido` | — |
| `required` | Passkey（UV） | 要求 Passkey 第二因素 | 直接发会话 `fido` | — |
| `required` | 因子被平台关闭 | 进入绑定另一因子 | 同左 | 凭证保留，UI 显示「已绑定·平台已关闭」 |

- 任何进入「绑定」的路径都必须同时提供 TOTP 与 Passkey 两种选择；不满足则设置变更阶段就被拒绝（第 9 节）。
- `PasskeySatisfiesMfa=false` 时，上表中 Passkey 列改为「要求 TOTP 或进入绑定」；平台只允许 Passkey 且该开关为 false 时，`required` 设置直接拒绝。

## 4. 登录流程

### 4.1 密码登录

1. 校验密码、账号状态、锁定。
2. 计算 `effectiveRequired`（第 3.1 节）。
3. 若不需要 MFA → 发会话 `amr=["pwd"]`。
4. 若需要且已有可用因子 → 创建 `MfaVerify` 挑战（5 分钟），返回 `challengeId`、`allowedMethods`（`totp`/`passkey`/`recovery`）。
5. 若需要且无可用因子 → 创建 `MfaEnrollment` 挑战（5 分钟），返回 `allowedMethods`（`totp`/`passkey`）。
6. 用户端必须按 `allowedMethods` 渲染；不得只显示验证码框。

### 4.2 挑战校验

- `POST /api/auth/mfa/totp/verify`：TOTP。
- `POST /api/auth/mfa/passkey/begin` + `/complete`：Passkey 第二因素（MFA-1 新增）。
- `POST /api/auth/mfa/recovery/verify`：恢复码（MFA-1 新增）。
- 成功：删除挑战，`amr = 原 amr + 因子`（`otp`/`fido`/`recovery`），签发会话。
- 失败：挑战保留但累加尝试；达到 5 次删除挑战并要求重新登录。
- 挑战绑定：`user_id`、`purpose`、原 `amr`、`challenge_cookie`（HttpOnly，5 分钟）。校验时必须同时匹配；不再仅靠 IP。

### 4.3 绑定

- 登录期：`/api/auth/mfa/enroll/totp/begin|complete` 与 `/api/auth/mfa/enroll/passkey/begin|complete`。
- 账户页：`/api/account/mfa/totp/*`、`/api/account/passkeys/*`；`begin` 需会话，`complete` 需 `reauth`。
- 绑定成功即生成恢复码（若尚无），展示一次；未保存可重新生成（旧码作废，需 `reauth`）。
- 绑定 TOTP 成功时把该次验证写入会话 `elevated_at`（沿用现有行为）。

### 4.4 删除与重置

- 删除最后一个因子：**拒绝**（`409 last_factor`）；必须先绑定新因子。
- 删除因子：需 `reauth`；撤销**当前会话**（Q37）与所有派生令牌；清 `elevated_at/elevated_method`。
- 管理员重置：删除该用户全部 TOTP/Passkey/恢复码，撤销全部会话与令牌；下次登录强制重绑；写审计 `user.mfa.reset`。
- 重置前做绑定路径检查：无可用绑定路径时拒绝（第 9 节）。

## 5. 因子

### 5.1 TOTP

- 160-bit Base32 secret；Data Protection 加密存储。
- 校验窗口 ±1 步（30s）；`Credential.Metadata` 记录最后接受的时间步，严格递增防重放；行版本 `xmin` 兜底并发。
- 一个用户一条 TOTP；并发绑定返回 `409 totp_already_bound`。
- 平台关闭 TOTP：凭据保留但不可用；UI 显示「已绑定·平台已关闭」，允许删除或替换。

### 5.2 WebAuthn Passkey

- 注册、登录、step-up 全部使用 `UserVerificationRequirement.Required`。
- 认证器不支持 UV 时拒绝注册为 MFA 因子（可提示改用 TOTP）。
- 记录 `credential_id`、公钥、`sign_count`、`transports`、`aaguid`、名称、`is_discoverable`（按认证器实际能力）。
- `sign_count` 非 0 时必须严格递增，否则判定克隆并拒绝，写审计。
- 存量 `UV=Preferred` 注册的 Passkey：标记 `mfa_eligible=false`；用户重新注册后升级为可用 MFA 因子。

### 5.3 恢复码

- 首次绑定任一因子时生成 10 个，每个 10 位 Base32（Crockford，去除易混字符）。
- 仅存 Argon2id 哈希；明文只在生成响应出现一次。
- 一次性；使用后删除并写审计 `auth.mfa.recovery_used`。
- 剩余 <3 个时提示重新生成；重新生成需 `reauth`，旧码全部作废。
- 恢复码可用于登录 MFA 挑战与 step-up `mfa` 级；AMR 记为 `recovery`。

## 6. 尝试限制与锁定

| 场景 | 阈值 | 处置 |
|---|---|---|
| 密码失败 | 10 次 / 15 分钟 | 账号锁定 15 分钟（持久化） |
| MFA 失败 | 5 次 / 15 分钟 | 账号 MFA 锁定 15 分钟（持久化，新增） |
| 单挑战失败 | 5 次 | 删除挑战，要求重新登录 |
| 登录限流 | 30 次/分/IP | 429 |
| MFA 校验限流 | 20 次/分/IP | 429 |
| step-up 限流 | 10 次/分/IP | 429 |

- MFA 失败计数按 `user_id` 落库，不只在内存；成功即清零。
- MFA 锁定期间即使密码正确也返回 `403 mfa_locked`。
- 挑战尝试次数随挑战持久化；进程重启不重置。

## 7. H1–H6 修复

### H1 令牌路径复核

- `refresh_token` 与 `authorization_code` 签发前加载用户与当前策略：
  - `effectiveRequired && !SatisfiesMfa(session.amr, policy)` → 拒绝 `invalid_grant`，撤销该会话与 refresh token。
- `SessionSecurityReconciler`：策略变更时撤销**所有不满足**的会话，不再只撤销无因子用户。
- 用户 `MfaRequired` 变更：撤销该用户全部会话与令牌。
- 会话认证层 `mfa_required` 时同时撤销数据库会话（不再只清 Cookie）。

### H2 登录绑定双因子

- 新增 Passkey 登录期绑定端点；`allowedMethods` 同时包含 `totp`/`passkey`。
- 设置校验：`required` + 仅 Passkey 时，要求 `PasskeySatisfiesMfa=true`；否则拒绝保存。
- `MfaRequirementGuard` 增加「登录可绑定」检查：至少一种启用因子可在登录期完成绑定。
- 前端 `mfa_enrollment_required` 失败时不得停留在密码模式，必须显示两种绑定入口。

### H3 optional 已绑定即验证

- `effectiveRequired` 按第 3.1 节计算；`optional` + 有可用因子 → 要求验证。
- 用户无自助「关闭 MFA」入口；删除最后因子被拒绝。

### H4 UV=required

- 见 5.2；`MfaPolicy.Satisfies` 只认 `mfa_eligible=true` 的 Passkey。
- 管理面与账户页显示每把 Passkey 的「可用于 MFA」状态。

### H5 账号级 MFA 锁定

- 见第 6 节；新增 `identity.mfa_attempts`（`user_id`、`failed_count`、`locked_until`、`updated_at`），或复用用户表字段。
- 失败审计 `auth.mfa.failed` 带剩余次数（不回传具体阈值给匿名方）。

### H6 删除因子撤销当前会话

- 见 4.4；当前会话与派生令牌全部撤销，强制重新登录。
- `elevated_at/elevated_method` 清空；step-up 窗口立即失效。

## 8. Step-up

- 级别：
  - `reauth`：密码 / TOTP / Passkey / 恢复码。
  - `mfa`：TOTP / Passkey / 恢复码（不允许密码）。
- 窗口 15 分钟；`elevated_at` 必须满足 `now - elevated_at <= window` 且 `elevated_at <= now + 60s`（拒绝未来时间戳）。
- `hasFactors` 只统计平台启用且 `mfa_eligible` 的因子；否则返回 `mfa_enrollment_required`，不再返回 `reauth_required` 死循环。
- 敏感操作清单：
  - 修改密码、绑定/解绑/重置 MFA、重新生成恢复码。
  - 签发/吊销 API 密钥。
  - 删除服务器、重置 Agent 身份、创建入网 token、吊销证书。
  - 发起终端会话、写文件/删除文件、覆盖上传。
  - 审批/驳回/删除命令、删除传输台账、删除终端会话。
  - 修改全局安全策略与 MFA 设置。
  - M3.1：批量命令、Agent 自更新推送。

## 9. 策略变更影响分析与自锁防护

### 9.1 不变量

任何影响 MFA 可用性的变更，保存前必须预检；只要存在「当前必须验证 MFA、变更后将失去全部可用因子且无绑定路径」的用户，操作**直接拒绝**，返回 `409 mfa_lockout_risk`，`details` 含受影响用户数量与前 20 个用户标识。

### 9.2 覆盖操作

| 操作 | 预检 |
|---|---|
| 关闭 TOTP/Passkey | 仅依赖该因子的生效用户 |
| `optional/disabled → required` | 无可用因子且无绑定路径的用户 |
| `required → optional/disabled` | 不构成锁死，允许 |
| 设置用户 `MfaRequired=true` | 该用户无可用因子且无绑定路径 |
| 删除最后一个因子 | 一律拒绝 |
| 管理员重置 MFA | 重置后无绑定路径则拒绝 |
| 管理员删除他人因子 | 按被操作用户预检 |
| `PasskeySatisfiesMfa=false` | 仅靠 Passkey 满足 MFA 的用户 |

- `disabled` 下不触发（因子休眠）。
- 预检包含操作者本人；唯一管理员不能关闭自己的最后因子。
- 影响分析结果写审计 `security.mfa.impact_checked`。

### 9.3 例外

- UI/API 无覆盖入口。
- 仅 CLI `cardo security mfa --force` 可越过，必须提供 `--reason`，执行前打印受影响用户，执行后写审计 `security.mfa.forced`。
- 用于安全事件（如 TOTP 实现被曝漏洞）需要立即关闭因子的场景。

## 10. 恢复与 break-glass

- `cardo admin reset-mfa --user <name>`：要求服务器 shell 权限；删除该用户全部因子、撤销全部会话；写审计；下次登录强制重绑。
- `cardo admin unlock --user <name>`：解除密码/MFA 锁定；写审计。
- 不接受远程调用；CLI 只在控制面主机可执行。
- 文档必须在「本机环境」与运维手册中写明。

## 11. OIDC 与机器凭据

- refresh/authcode 按 H1 复核。
- `client_credentials`、网关 API Key、Agent mTLS 证书不参与 MFA。
- `acr_values`/`acr` 在 MFA-2 实现；MFA-1 不新增声明。
- OIDC 联合登录（Cardo 作为 RP）信任上游 IdP 的 MFA，不再二次强制；本地账号一律走本地 MFA。

## 12. 多实例

- M3/MFA-1 单实例：挑战、ceremony、恢复码生成中间态在进程内；Data Protection 密钥环本机。
- 多实例部署必须共享挑战存储与密钥环，属 MFA-2；在此之前文档明确「单实例」。

## 13. 验收矩阵

| 场景 | 期望 |
|---|---|
| `disabled` + 用户 true | 不要求 MFA；关因子不锁人 |
| `optional` + 仅 TOTP | 登录要求 TOTP |
| `optional` + 仅 Passkey | 密码登录要求 Passkey 第二因素 |
| `required` + 无因子、TOTP 开启 | 登录进入绑定，可选择 TOTP 或 Passkey |
| `required` + 无因子、仅 Passkey 开启 | 登录进入 Passkey 绑定，不锁死 |
| `required` + 仅 Passkey、密码登录 | 可使用 Passkey 完成第二因素 |
| `required` + 关 TOTP 但有用户仅依赖 TOTP | 保存被拒绝 `mfa_lockout_risk` |
| `required` + 删除最后一个因子 | 拒绝 |
| 删除因子 | 当前会话立即失效 |
| 策略收紧后旧 refresh token | 换票被拒绝并撤销 |
| MFA 连续失败 5 次 | 锁定 15 分钟，重启不解除 |
| 恢复码登录 | 成功一次后失效 |
| Passkey UV 不支持 | 不允许注册为 MFA 因子 |
| CLI `--force` 关 TOTP | 成功，审计可见受影响用户 |
| 唯一管理员重置自己 | 允许但需 CLI；重置后强制重绑 |

## 14. MFA-1 实施记录（2026-12-03）

> 状态：已实施，待项目负责人按 §13 逐格验收。本节只记录落地位置与运行方式，不改变前文契约。

### 14.1 数据与判定

- 迁移 `Mfa1RecoveryAndAttempts`：
  - `identity.mfa_recovery_codes`（Argon2id 哈希、`used_at`、用户级联删除）。
  - `identity.users.mfa_failed_count`、`mfa_locked_until`。
  - `identity.passkeys.mfa_eligible`，存量 Passkey 回填 `false`。
  - `identity.login_challenges`：登录挑战落库，含 `attempts` 与 challenge cookie 令牌哈希，过期由 `OidcCleanupService` 清理。
- 判定集中在 `MfaPolicy`：`EffectiveRequired`（disabled / required / optional + 已绑定即验证 / 用户级 true）、`SatisfiesSession`（otp / fido / recovery）。
- `MfaRequirementGuard` 只接受用户级 `null` 或 `true`；消费 `MfaImpactService` 对设置、重置与因子变更做影响分析，拒绝 `409 mfa_lockout_risk` 并返回受影响用户。

### 14.2 登录与因子

- 新增接口：
  - `POST /api/auth/mfa/passkey/begin|complete`（Passkey 第二因素）。
  - `POST /api/auth/mfa/recovery/verify`（恢复码）。
  - `POST /api/auth/mfa/enroll/passkey/begin|complete`（登录期 Passkey 绑定）。
  - `GET /api/account/mfa/recovery-codes`、`POST /api/account/mfa/recovery-codes/regenerate`。
- 登录响应新增 `recoveryCodes`（首次绑定一次性展示）与 `allowedMethods` 绑定方式；挑战使用 HttpOnly `cardo.mfa-challenge` cookie 绑定浏览器。
- 挑战失败 5 次销毁；账号级 MFA 失败 5 次锁定 15 分钟；密码锁定与 MFA 锁定分离。
- WebAuthn 注册、登录、step-up 全部改为 `UserVerificationRequirement.Required`；只有 UV=required 的新注册才 `mfa_eligible=true`。
- 删除最后一个因子返回 `409 last_factor`；删除因子撤销当前会话与派生令牌，强制重新登录。
- 管理员重置会清除全部因子与恢复码，并在非 `disabled` 策略下把用户级 `MfaRequired` 置为 `true`，确保下次登录强制重绑。

### 14.3 令牌路径与会话

- `MfaSessionGuard` 接入 `RefreshTokenGrantHandler` 与 `AuthorizationCodeGrantHandler`：按当前策略复核会话 AMR，不满足返回 `invalid_grant` 并撤销会话与令牌族。
- 平台 MFA 设置变更后 `SessionSecurityReconciler` 逐会话复核并撤销不满足会话；用户 `MfaRequired` 变更撤销该用户全部会话与令牌。
- 会话认证层遇到 `mfa_required` 时同时撤销数据库会话，不再只清 Cookie。

### 14.4 CLI break-glass

```powershell
dotnet run --project tools/Cardo.Cli -- admin reset-mfa --user <登录名>
dotnet run --project tools/Cardo.Cli -- admin unlock --user <登录名>
dotnet run --project tools/Cardo.Cli -- security mfa --disable totp --force --reason "<原因>"
dotnet run --project tools/Cardo.Cli -- security mfa --enable totp --reason "<原因>"
```

- 连接串取 `--connection` 或环境变量 `ConnectionStrings__Default`。
- 仅控制面主机可执行；重置/解锁写 `user.mfa.reset`、`user.unlocked`，强制关闭因子写 `security.mfa.forced` 并记录原因与受影响用户。
- 存量 Passkey 迁移后为 `mfa_eligible=false`，需用户重新注册才能计入 MFA；这是 UV=required 的预期代价。

### 14.5 验收要点

1. 应用迁移后，用两个账号覆盖 §13 矩阵；重点确认 `optional` 已绑定即验证、Passkey 第二因素、恢复码一次性、删除因子立即登出。
2. 管理员连续输错 MFA 5 次，确认 15 分钟内密码正确也返回 `mfa_locked`，重启面板后仍锁定。
3. 收紧策略（如 required / 关闭 TOTP）时确认 `mfa_lockout_risk` 返回受影响用户；用 CLI `--force` 越过并检查审计。
4. 登录并完成一次绑定后确认恢复码只出现一次；重新生成后旧恢复码立即失效。
5. 删除最后一个因子被拒绝；删除非最后因子后当前会话立即失效。
