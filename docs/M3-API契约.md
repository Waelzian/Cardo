# M3 控制面板 API 契约

> 状态：已确认（2026-12-02）。本文是 M3 服务器控制面 HTTP/WebSocket 接口的唯一权威；业务语义见 [M3-设计](M3-设计.md)。
> 仅列服务器控制面；网关、身份、平台接口见各自文档。

## 1. 通用约定

- Base path：`/api/servers`；入网端点单独在代理端口 `/server-agent/v1/enroll`。
- 认证：浏览器 Cookie 会话（`SessionScheme`）；入网端点 mTLS/匿名 + 一次性 token。
- 请求/响应：`application/json; charset=utf-8`；上传/下载为流式。
- 请求 ID：响应头 `X-Request-Id`；审计与错误包络使用同一值。
- 时间：RFC3339 UTC 毫秒，例如 `2026-12-02T08:37:24.123Z`。
- ID：UUIDv7 字符串。
- 权限：`servers.read/write/operate/approve/files/terminal`；step-up 级别 `reauth`/`mfa` 见 [MFA-设计](MFA-设计.md)。
- 所有写操作返回 `409` 时不产生部分写入；审计与状态同事务。

## 2. 分页与过滤

- 查询参数：`limit`（默认 50，最大 100；传输台账最大 200）、`cursor`。
- 响应：

```json
{ "items": [ ... ], "nextCursor": "eyJ0IjoiMjAyNi0xMi0wMlQwODozNzoyNC4xMjNaIiwiaWQiOiIuLi4ifQ" }
```

- `cursor` 为 base64url 编码的 `(created_at, id)`；非法游标返回 `400 invalid_cursor`。
- 服务器列表过滤：`status=active|disabled`、`environmentId=`、`tag=`、`q=`（名称/主机名/地址/标签）。
- 命令/传输/终端列表过滤：`status=`、`since=`、`until=`。

## 3. 错误码

| code | HTTP | 含义 |
|---|---|---|
| `validation_failed` | 400 | 字段校验失败，`details.fields` 列出字段 |
| `invalid_cursor` | 400 | 游标非法或已过期 |
| `invalid_transition` | 409 | 状态机非法迁移 |
| `no_targets` | 400 | 批量/更新目标筛选为空 |
| `too_many_targets` | 400 | 批量目标超过 500 台 |
| `invalid_target` | 400 | 目标选择方式不合法（三选一） |
| `release_exists` | 409 | 同版本/平台/架构发行包已存在 |
| `release_in_use` | 409 | 发行包已被更新任务引用，不能删除 |
| `conflict` | 409 | 并发冲突（`xmin`/唯一约束），可重试 |
| `idempotency_conflict` | 409 | 同一 `Idempotency-Key` 请求体不同 |
| `not_found` | 404 | 资源不存在或已删除 |
| `forbidden` | 403 | 缺少权限 |
| `reauth_required` | 403 | 需要 step-up（`reauth` 级） |
| `mfa_enrollment_required` | 403 | 需要先绑定 MFA |
| `mfa_lockout_risk` | 409 | 操作会造成用户锁死，`details.affectedUsers` |
| `server_disabled` | 409 | 服务器已停用 |
| `server_read_only` | 409 | 服务器只读 |
| `files_disabled` | 403 | 文件能力未开启 |
| `terminal_disabled` | 403 | 终端能力未开启 |
| `agent_offline` | 409 | Agent 不在线 |
| `agent_bulk_unavailable` | 409 | Agent 数据通道未就绪或已断开 |
| `agent_degraded` | 409 | Agent 连接降级，拒绝写操作 |
| `file_exists` | 409 | 目标已存在 |
| `file_conflict` | 409 | 编辑保存时哈希不匹配，`details.expectedSha256/actualSha256` |
| `file_too_large` | 413 | 超过单文件上限 |
| `path_not_allowed` | 403 | 路径不在根目录白名单内 |
| `transfer_in_progress` | 409 | 同一传输仍有在途数据 |
| `quota_exceeded` | 429 | 并发终端/传输超限 |
| `rate_limited` | 429 | 限流 |
| `dependency_unavailable` | 503 | 数据库/代理等依赖不可用 |
| `internal_error` | 500 | 未分类错误 |

前端只判 `code`，不匹配文案；`message` 仅用于兜底展示。
字段级校验使用 `invalid_*`（如 `invalid_name`、`invalid_metric`、`invalid_webhook`、`invalid_scope`、`invalid_target`、`invalid_expected_sha256`），`details.fields` 给出字段与原因。

## 4. 权限与审计矩阵

| 端点 | 权限 | step-up | 审计 |
|---|---|---|---|
| `GET /api/servers` | `servers.read` | — | — |
| `POST /api/servers` | `servers.write` | — | `server.created` |
| `GET /api/servers/{id}` | `servers.read` | — | — |
| `PUT /api/servers/{id}` | `servers.write` | — | `server.updated`（含变更字段 before/after） |
| `DELETE /api/servers/{id}` | `servers.write` | mfa | `server.deleted` |
| `POST /{id}/enrollment-tokens` | `servers.write` | mfa | `server.enrollment_token_created` |
| `POST /{id}/agent/revoke` | `servers.write` | mfa | `server.agent.revoked` |
| `GET /{id}/telemetry` | `servers.read` | — | — |
| `GET /{id}/agent/certificate` | `servers.read` | — | `server.agent.certificate_read` |
| `GET /{id}/inventory` | `servers.read` | — | — |
| `POST /{id}/inventory/refresh` | `servers.operate` | — | `server.inventory.refreshed` |
| `GET /{id}/containers/{cid}/logs` | `servers.read` | — | `server.container.logs_read` |
| `GET /{id}/commands` | `servers.read` | — | — |
| `GET /{id}/commands/{cid}` | `servers.read` | — | `server.command.read` |
| `POST /{id}/commands` | `servers.operate` | — | `server.command.requested` |
| `POST /{id}/commands/{cid}/approve` | `servers.approve` | mfa | `server.command.approved` |
| `POST /{id}/commands/{cid}/reject` | `servers.approve` | mfa | `server.command.rejected` |
| `DELETE /{id}/commands/{cid}` | `servers.write` | mfa | `server.command.deleted` |
| `GET /{id}/files` | `servers.files` | — | `server.file.list` |
| `GET /{id}/files/download` | `servers.files` | — | `server.file.download` |
| `POST /{id}/files/upload` | `servers.files` | — | `server.file.upload` |
| `POST /{id}/files/overwrite` | `servers.files` | mfa | `server.file.upload` |
| `POST /{id}/files/mkdir` | `servers.files` | — | `server.file.mkdir` |
| `POST /{id}/files/rename` | `servers.files` | — | `server.file.rename` |
| `POST /{id}/files/delete` | `servers.files` | mfa | `server.file.delete` |
| `GET /{id}/transfers` | `servers.files` | — | — |
| `DELETE /{id}/transfers/{tid}` | `servers.write` | mfa | `server.transfer.deleted` |
| `POST /{id}/terminal-sessions` | `servers.terminal` | mfa | `server.terminal.open` |
| `GET /{id}/terminal-sessions` | `servers.terminal` | — | — |
| `GET /{id}/terminal-sessions/{sid}/recording` | `servers.terminal` | — | `server.terminal.replay` |
| `GET /{id}/terminal-sessions/{sid}/ws` | `servers.terminal` + ticket | — | `server.terminal.open` |
| `DELETE /{id}/terminal-sessions/{sid}` | `servers.write` | mfa | `server.terminal.session_deleted` |
| `POST /api/servers/tasks` | `servers.operate` | — | `server.task.created` |
| `GET /api/servers/tasks`、`/{tid}` | `servers.read` | — | — |
| `POST /api/servers/tasks/{tid}/approve\|reject` | `servers.approve` | mfa | `server.task.approved` / `server.task.rejected` |
| `GET /api/servers/alert-rules`、`alert-events` | `servers.read` | — | — |
| `POST/PUT/DELETE /api/servers/alert-rules` | `servers.write` | — | `server.alert_rule.created/updated/deleted` |
| `GET /api/servers/agent-releases`、`agent-update-jobs` | `servers.read` | — | — |
| `POST /api/servers/agent-releases` | `servers.write` | mfa | `server.agent_release.created` |
| `DELETE /api/servers/agent-releases/{id}` | `servers.write` | — | `server.agent_release.deleted` |
| `POST /api/servers/agent-update-jobs`、`/{id}/resume` | `servers.write` | mfa | `server.agent_update_job.created` / `resumed` |
| `GET /api/servers/{id}/files/content` | `servers.files` | — | `server.file.read` |
| `PUT /api/servers/{id}/files/content` | `servers.files` | mfa | `server.file.edit` |

- `servers.read` 只看到终端会话计数/最近时间等元数据，不能列出或下载 `.cast`。
- `PUT /api/servers/{id}` 修改 `read_only/files_enabled/terminal_enabled` 时实时下发 `SessionConfigUpdate`；审计记录变更前后值。

## 5. 服务器

### 5.1 列表

`GET /api/servers?limit=&cursor=&status=&environmentId=&tag=&q=`

响应项：

```json
{
  "id": "0193...",
  "name": "prod-web-01",
  "hostname": "web01",
  "address": "10.0.0.11",
  "environmentId": "...",
  "tags": ["prod", "web"],
  "status": "active",
  "readOnly": true,
  "filesEnabled": false,
  "terminalEnabled": false,
  "agent": { "online": true, "degraded": false, "version": "1.4.0", "lastHeartbeatAt": "...", "filesRoots": ["/srv/app"] },
  "createdAt": "...",
  "updatedAt": "..."
}
```

### 5.2 创建/更新/删除

- `POST /api/servers`：`name`、`hostname`、`address`、`environmentId`、`tags`、`readOnly`、`filesEnabled`、`terminalEnabled`、`approvalActions`。
  - `approvalActions` 为空数组 = 全部免审批；省略时使用推荐默认 `["service.stop","container.stop"]`。
  - 默认 `readOnly=true`、能力关闭。
- `PUT /api/servers/{id}`：同上字段 + `status`；`status=disabled` 触发停用语义。
- `DELETE /api/servers/{id}`：软删除；吊销证书；终止会话；返回 204。

### 5.3 入网与证书

- `POST /api/servers/{id}/enrollment-tokens`：返回 `token`（仅一次）、`expiresAt`、`enrollCommand`。
- `POST /server-agent/v1/enroll`：`{ token, csr, agentVersion, capabilities, reportIntervalSeconds }`；返回 `{ certificatePem, caPem, serverId }`。
- `POST /api/servers/{id}/agent/revoke`：吊销当前证书并终止会话。
- `GET /api/servers/{id}/agent/certificate`：`serial`、`notBefore`、`notAfter`、`revokedAt`、`previousSerial`。

## 6. 遥测与库存

- `GET /api/servers/{id}/telemetry?window=10m|30m|1h|6h|24h`
  - 响应 `{ window, resolution: "15s"|"1m", samples: [...] }`。
  - `samples[]`：`sampledAt`、`cpuUsedPercent`、`memoryUsedBytes`、`memoryAvailableBytes`、`swapUsedBytes`、`load1/5/15`、`diskUsedPercent`（挂载点数组，含 `mount/device/totalBytes/usedBytes/usedPercent`）、`diskIoReadBytes/WriteBytes`、`networkRxBytes/TxBytes`（累计计数）、`uptimeSeconds`、`processCount`；另返回派生速率 `netRxBytesSec/netTxBytesSec` 供图表直接使用（按累计计数器与样点间隔推导，15s/1min 为区间平均）。
- 实时 1s 序列：`GET /api/servers/{id}/telemetry/live`（M3.0a 新增）
  - 返回最近 15 分钟 1s 样本（仅被查看服务器保留）；无数据时返回 `[]`。
- `GET /api/servers/{id}/inventory`：`services[]`、`containers[]`、`collectedAt`、`truncated`。
- `POST /api/servers/{id}/inventory/refresh`：`202` + `requestId`；结果通过 inventory 接口读取。
- `GET /api/servers/{id}/containers/{containerId}/logs?tail=200`：文本流；`X-Truncated: true` 表示超过 1MiB。

## 7. 命令

- `POST /api/servers/{id}/commands`
  - Header `Idempotency-Key` 必填。
  - Body：`{ "action": "service.restart", "target": "nginx", "reason": "..." }`。
  - 响应：`{ "command": { ... } }`；命中审批返回 `pending_approval`。
- `GET /api/servers/{id}/commands?status=&limit=&cursor=`：摘要，不含 `output/error`。
- `GET /api/servers/{id}/commands/{cid}`：详情，含 `output`（≤16KiB）、`outputTruncated`、`exitCode`、`error`。
- `POST /{cid}/approve`、`POST /{cid}/reject`：仅 `pending_approval`；禁止自批（`403 forbidden`，`details.reason=self_approval`）。
- `DELETE /{cid}`：仅终态。

### 7.1 批量任务（M3.1）

- `POST /api/servers/tasks`：Header `Idempotency-Key` 必填；Body `{ action, target, reason, selector: { serverIds?, tag?, environmentId? } }`，三选一。
- 每台目标服务器生成一条子命令；任务内最多 5 条 `running`，单台失败只影响该项；目标上限 500 台（标签/环境同理），超出返回 `400 too_many_targets`。
- 批量审批在一个事务内完成；槽位释放后由终态回写与 15s 后台泵补发，不依赖单次请求。
- `GET /api/servers/tasks?limit=&cursor=`：任务头与计数（`total/pendingApproval/queued/running/succeeded/failed/rejected`），`status` 为 `pending_approval` / `running` / `succeeded` / `failed` / `rejected` / `partial`。
- `GET /api/servers/tasks/{id}`：任务头与逐台 `items[]`（serverId、serverName、commandId、status、exitCode、reason）。
- `POST /api/servers/tasks/{id}/approve|reject`：批量处理 `pending_approval` 子命令，需 `servers.approve` + mfa；禁止申请人自批。
- 审计：`server.task.created/approved/rejected`；子命令仍记 `server.command.*`。

## 7.2 指标告警（M3.1）

- `GET /api/servers/alert-rules`：规则列表。
- `POST /api/servers/alert-rules`、`PUT /{id}`、`DELETE /{id}`：需 `servers.write`；作用范围为 `all` / `server` / `tag`。
- `GET /api/servers/alert-events?state=&limit=&cursor=`：事件游标分页，`state` 为 `firing` / `resolved`。
- 事件字段：`ruleName`、`serverName`、`metric`、`comparator`、`threshold`、`observedValue`、`state`、`startedAt`、`resolvedAt`、`lastNotifiedAt`、`notifyError`。
- 评估每 30 秒读取 1 分钟 rollup；同一规则/服务器只保留一个未恢复事件；持续时长要求**连续采样桶**，缺桶或数据超过 10 分钟未更新时收敛为 `resolved`（原因 `data_unavailable`）。
- 告警指标只收录瞬时值/速率（CPU、内存、负载、网络速率、磁盘使用率、进程数）；累计计数器（`disk.io_*`、`uptime.seconds`）不参与阈值告警。
- 通知：邮件复用平台 SMTP；webhook POST `alert.fired` / `alert.resolved`，拒绝环回与链路本地目标。

## 7.3 Agent 自更新（M3.1）

- `GET /api/servers/agent-releases`：发行包列表；`POST` 使用 `multipart/form-data`（version/platform/arch/file，需 mfa，单包 ≤200MiB），`DELETE /{id}`。
- `POST /api/servers/agent-update-jobs`：`{ releaseId, scopeMode: all|tag|servers, scopeValue?, serverIds? }`，需 mfa；任务自动分三阶段。
- `GET /api/servers/agent-update-jobs?limit=&cursor=`、`GET /{id}`：任务与逐台状态（`pending/running/succeeded/failed/skipped`）。
- `POST /api/servers/agent-update-jobs/{id}/resume`：仅 `paused`；当前批次失败目标重置为 pending 并重新开始等待窗口，需 mfa。
- 平台/架构不匹配、或代理已经是目标版本的目标记为 `skipped`/`succeeded`（附说明），不计入失败、不暂停灰度；等待代理上线的超时从**当前批次开始时间**起算。
- `GET /server-agent/updates/{releaseId}?token=`：代理匿名下载，令牌 30 分钟；发行包由面板 ECDSA P-256 签名清单。
- 代理在 `SessionAck.update_public_key` 获取公钥；更新结果通过 `AgentUpdateResult` 回报，成功以重连后的 `SessionHello.agent_version` 确认。

## 8. 文件

- `GET /api/servers/{id}/files?path=`：`entries[]`（name、path、isDirectory、size、modifiedAt、mode）、`truncated`。面板以 `agent.filesRoots[0]` 作为文件页签默认路径；代理根目录为空时所有文件请求返回 `403 path_not_allowed`。
- `GET /api/servers/{id}/files/download?path=`：流式；响应头 `Content-Length`；SHA-256 以 `X-File-Sha256` trailer 在流结束后返回（支持 trailer 的客户端读取）；失败 `Abort`。
- `POST /api/servers/{id}/files/upload?path=`：`application/octet-stream`；Header `X-Transfer-Id`；目标存在返回 `409 file_exists`；成功 `201` + `sha256`。M3.0b 起面板与 Agent 之间走 bulk 数据通道，HTTP 契约不变。
- `POST /api/servers/{id}/files/overwrite?path=`：同上，需 mfa。
- `POST /api/servers/{id}/files/mkdir`：`{ path }`。
- `POST /api/servers/{id}/files/rename`：`{ path, destination }`。
- `POST /api/servers/{id}/files/delete`：`{ path, recursive }`；递归需 mfa。
- `GET /api/servers/{id}/transfers?limit=&cursor=`：`id`、`direction`、`path`、`status`、`sizeBytes`、`sha256`、`startedAt`、`completedAt`、`error`。
- `DELETE /api/servers/{id}/transfers/{tid}`：仅终态。

### 8.1 在线文件编辑（M3.1，协议先定）

- `GET /api/servers/{id}/files/content?path=`：返回 `{ content, sha256, encoding: "utf-8", size, truncated, readOnly }`；>2MB 或二进制返回 `readOnly=true` 且 `content=null`。
- `PUT /api/servers/{id}/files/content`：`{ path, content, expectedSha256 }`；需 mfa；`expectedSha256` 与代理磁盘当前内容不一致时 `409 file_conflict`；成功返回新 `sha256` 与字节数。
- 读取响应另含 `hasBom`、`crlf`、`encoding`；`expectedSha256` 为空表示另存副本，不校验基线，且不会覆盖同名文件（存在返回 `409 file_exists`）。
- 审计 `server.file.read`（含读取失败）与 `server.file.edit`（前后哈希与字节数），编辑审计与上传台账同一事务。

## 9. 终端

- `POST /api/servers/{id}/terminal-sessions`：`{ shell?, cols, rows }`；返回 `{ sessionId, ticket, expiresAt }`；需 `servers.terminal` + mfa。
- `GET /api/servers/{id}/terminal-sessions?limit=&cursor=`：`id`、`openedAt`、`closedAt`、`closeReason`、`actorId`、`recorded`。
- `GET /{sid}/recording`：`application/x-asciicast`；支持 `Range`；写审计。
- `GET /{sid}/ws`：WebSocket；子协议 `cardo.terminal.v1`，`ticket` 通过子协议或 query 传递；帧格式见 [M3-Agent协议 §7](M3-Agent协议.md)。
- `DELETE /{sid}`：仅 `closed`；删除录制文件与台账。

## 10. 兼容与变更

- 破坏性变更随 M3.0a 一次性发布；不保留旧字段兼容层。
- 新增字段向后兼容；删除/改名字段必须在本文登记并升 `M3-API` 版本号。
- Agent 协议版本见 [M3-Agent协议 §10](M3-Agent协议.md)。
