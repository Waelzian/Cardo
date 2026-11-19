# 保存与 YARP 应用确认分离

> 状态：accepted（2026-11-19）。

“已保存”与“已生效”是两个事实。保存事务提交后，管理数据与新 pointer 已持久化，但 YARP 可能尚未重载。运行面重载后以 YARP `IConfigChangeListener.ConfigurationApplied` 确认该版本实际生效；`GetConfig()` 返回的 `GatewayProxyConfig` 携带 pointer 版本，监听器只把该版本标记为 applied。

保存与手动重试都通过 `GatewayConfigurationStatus` 等待确认，超时由 `Gateway:ApplyTimeoutSeconds`（默认 5 秒，1–30）控制：

- 已确认：`applied`，响应报告“已保存并生效（版本 N）”。
- 未确认：`pending`，响应报告“已保存，尚未生效（等待应用）”；YARP 完成后状态接口自动变为 applied。
- YARP 加载/应用失败：`failed`，`lastError` 只保留可操作摘要；管理数据不回滚，控制台显示“已保存、未生效”并提供“重试应用”。
- `POST /api/gateway/config/apply` 只重放当前 pointer 版本，不写管理数据、不产生新快照；同一坏版本持续返回 `failed` 时，需要修复配置或回滚 pointer。
- 状态是实例本地运行时状态，不落库；重启后从 pointer 重新加载并再次确认。阶段 4 控制台与网关同进程；阶段 8 多实例按实例聚合。

## 考虑过的替代方案

- **提交即报告已生效**：无法区分 YARP 重载失败，会误导管理员。被否决。
- **应用失败回滚管理数据**：事务已提交，回滚会丢失管理员已保存的修改，且与“重试同一版本”冲突。被否决。
- **无限自动重试同一坏版本**：会掩盖配置错误并放大日志与负载。被否决，改为手动重试或保存新版本。
- **把状态落库**：多实例下会写同一个状态行并互相覆盖，且状态本就随实例。被否决。

## 后果

- 保存请求最多等待 `ApplyTimeoutSeconds`；超时返回 `pending` 而不是失败，控制台轮询状态接口收敛。
- 状态接口返回 `Cache-Control: no-store`。
- 失败语义明确区分“保存失败”（400/409，未提交）与“已保存但未生效”（200 + apply.status）。
