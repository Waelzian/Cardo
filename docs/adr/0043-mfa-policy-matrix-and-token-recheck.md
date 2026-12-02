# MFA 策略矩阵与令牌路径复核

> 状态：accepted（2026-12-02）。修订 [ADR-0004](0004-session-lifetime-and-step-up.md) 的 MFA 判定范围。

## 背景

MFA 审计确认：登录第二因素只支持 TOTP；Passkey 只能主登录；`optional` 下自愿绑定因子不生效；强制绑定只支持 TOTP，存在锁死组合；WebAuthn UV 仅 `Preferred`；MFA 失败无账号级锁定；删除因子后当前会话仍满足 MFA；refresh token 与 authorization_code 路径不复核 MFA，策略收紧后最长 168 小时仍可换票。缺少恢复码、自锁防护与 break-glass。

## 决定

1. **生效要求**：`disabled` 全局关闭；`required` 强制；`optional` 下已绑定可用因子即强制。用户级 `MfaRequired` 只允许 `null/true`。
2. **双因子**：TOTP 与 WebAuthn 均可作为登录第二因素；登录期强制绑定同时支持两种。Passkey 计入 MFA 必须 `UV=required` 且 `mfa_eligible=true`。
3. **恢复码**：首次绑定强制生成 10 个一次性码，Argon2id 存储，可重新生成并作废旧码。
4. **令牌路径复核**：refresh 与 authorization_code 签发前按当前策略校验会话 `amr`；策略或用户要求变更时撤销所有不满足会话。
5. **删除因子**：撤销当前会话与派生令牌，强制重新登录；禁止删除最后一个因子。
6. **锁定**：密码 10 次/15 分钟；MFA 5 次/15 分钟；计数持久化。
7. **自锁防护**：任何会造成用户失去全部可用因子的设置/用户/因子变更直接拒绝（`mfa_lockout_risk`）；仅 CLI `--force` 可越过并写审计。
8. **break-glass**：CLI `admin reset-mfa` 与 `admin unlock`，仅控制面主机可执行。
9. **MFA-2 预留**：设备信任、按角色策略、`acr_values`/`acr`、多实例共享。

## 后果

- 存量 Passkey 若以 `UV=Preferred` 注册，标记 `mfa_eligible=false`，需重新注册。
- 策略收紧会立即撤销不满足的会话与 refresh token，用户需重新登录。
- 单实例限制不变；多实例共享在 MFA-2 解决。
- 验收按 [MFA-设计 §13](../MFA-设计.md) 的矩阵逐格执行。
