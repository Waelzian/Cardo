# M3 Agent 协议契约

> 状态：已确认（2026-12-02）。本文是 `proto/cardo/agent/v1/agent.proto` 与 Agent 行为边界的唯一权威；业务语义见 [M3-设计](M3-设计.md)。
> 本文定义的 `protocol_version = 2`；与 v1 的差异为破坏性变更，不保留兼容层。

## 1. 传输

- gRPC over mTLS，代理端口默认 `5443`。
- 服务：`cardo.agent.v1.AgentControl`
  - `ReportTelemetry(TelemetryBatch) returns (TelemetryAck)`
  - `RenewCertificate(RenewCertificateRequest) returns (RenewCertificateResponse)`
  - `Session(stream AgentMessage) returns (stream ServerMessage)` —— 控制流
  - `BulkSession(stream BulkFrame) returns (stream BulkFrame)` —— M3.0b bulk 流
- 连接参数：keepalive `time=30s`、`timeout=10s`、`permit_without_stream=true`；单消息上限 8MiB。
- 重连：指数退避 1s→30s；会话持续 >1 分钟后退避重置。
- 新连接顶掉旧连接，旧连接收到 `SessionTerminate{reason="replaced"}`。

## 2. 会话生命周期

1. Agent 建立 `Session`，发送 `SessionHello{server_id, agent_version, protocol_version, capabilities, sent_at_unix}`。
2. 控制面板校验证书 claim 与 `server_id` 一致，返回 `SessionAck{read_only, files_enabled, terminal_enabled, config_version, server_time_unix, update_public_key}`。
3. Agent 以 `SessionAck` 初始化状态；**收到 Ack 前一律按 `read_only=true` 处理**。
4. 控制面板可随时发送 `SessionConfigUpdate`；Agent 应用到当前会话并回 `ConfigApplied{config_version}`。
5. Agent 每 15s 至少发送一次遥测；控制面按 `3 × report_interval` 判定离线。
6. 终止：`SessionTerminate{reason}`；原因 `deleted|disabled|revoked|replaced|shutdown`。收到后 Agent 停止重连（`shutdown` 除外）。

## 3. 控制消息

### 3.1 Agent → 面板

| 消息 | 用途 |
|---|---|
| `SessionHello` | 会话建立 |
| `ConfigApplied` | 配置版本确认 |
| `InventorySnapshot` | 服务/容器库存（30s） |
| `CommandResult` | 命令结果（含 `exit_code`、`output`、`truncated`、`error_code`） |
| `TerminalOutput` | 终端输出（M3.0a 仍在控制流；M3.0b 迁 bulk） |
| `TerminalClosed` | 终端关闭（`reason`） |
| `TerminalInputDropped` | 输入丢弃计数（背压反馈） |
| `FileListResult` | 目录列表 |
| `FileReadResult` | 单文件读取（编辑用） |
| `FileOpResult` | mkdir/rename/delete/write 结果 |
| `AgentUpdateResult` | 自更新结果（`release_id`、`success`、`error_code`） |
| `AgentError` | 结构化错误（`code`、`message`、`request_id`、`retryable`） |

### 3.2 面板 → Agent

| 消息 | 用途 |
|---|---|
| `SessionAck` | 初始能力 |
| `SessionConfigUpdate` | 能力/只读变更 |
| `RefreshInventory` | 手动刷新 |
| `ExecuteCommand` | 白名单命令 |
| `FetchContainerLogs` | 容器日志 |
| `TerminalOpen` / `TerminalInput` / `TerminalResize` / `TerminalClose` | 终端 |
| `FileListRequest` | 目录列表 |
| `FileReadRequest` | 单文件读取（`path`、`max_bytes`） |
| `FileDownloadRequest` | 下载 |
| `FileUploadChunk` | 上传分块（首块含 `expected_sha256`、`atomic`） |
| `FileOpRequest` | mkdir/rename/delete |
| `AgentUpdate` | 自更新（版本、平台、哈希、下载地址、签名清单） |
| `CancelRequest` | 取消 `request_id` 对应操作 |
| `SessionTerminate` | 终止会话 |

## 4. 新增/变更字段

### 4.1 `SessionConfigUpdate`

```proto
message SessionConfigUpdate {
  bool read_only = 1;
  bool files_enabled = 2;
  bool terminal_enabled = 3;
  uint64 config_version = 4;
}
```

- 控制面在 `PUT /api/servers/{id}` 修改能力后立即发送；Agent 应用后回 `ConfigApplied`。
- 版本单调递增；Agent 忽略旧版本。

### 4.2 `CancelRequest`

```proto
message CancelRequest {
  string request_id = 1;
  string reason = 2; // timeout | user_cancelled | shutdown
}
```

- 面板对文件列表/操作/日志/下载超时后必须发送；Agent 终止对应操作并回 `AgentError{code="cancelled"}`。
- 长操作结果缓存 10 分钟，键为 `request_id`，便于面板重连后取回。

### 4.3 遥测批量

```proto
message TelemetryBatch {
  string server_id = 1;
  string agent_version = 2;
  uint32 report_interval_seconds = 3;
  repeated string capabilities = 4;
  string last_error = 5;
  repeated TelemetrySample samples = 6; // 5s 一批，通常 5 条
  string os = 7;
  string arch = 8;
  string kernel = 9;
  int32 cpu_cores = 10;
  int64 memory_total_bytes = 11;
  string host_instance = 12;
  repeated string files_roots = 13; // 文件根目录白名单；空表示拒绝文件访问
}

message TelemetrySample {
  int64 sampled_at_unix_ms = 1;
  double cpu_used_percent = 2;
  uint64 memory_used_bytes = 3;
  uint64 memory_available_bytes = 4;
  uint64 swap_used_bytes = 5;
  double load1 = 6;
  double load5 = 7;
  double load15 = 8;
  repeated DiskUsage disks = 9;
  uint64 disk_io_read_bytes = 10;
  uint64 disk_io_write_bytes = 11;
  map<string, NetworkCounters> networks = 12;
  uint64 uptime_seconds = 13;
  uint32 process_count = 14;
}
```

- 断线时样本进 60s 环形缓冲，重连后按时间顺序补发。
- 控制面按 `sampled_at` 幂等写入（同服务器同时间戳覆盖）。
- `files_roots` 随每批遥测上报，供面板文件页签选择默认根目录；为空表示代理拒绝一切文件访问。
- `net_rx_bytes_sec/net_tx_bytes_sec` 是**相邻 1s 采样**的瞬时速率；面板落库与展示时以 `networks` 累计计数器按样点间隔重新推导（15s 原始 = 区间平均，1min 聚合 = 桶平均），避免历史图出现大量 0 值。

### 4.4 `FileReadRequest/Result`

```proto
message FileReadRequest {
  string request_id = 1;
  string path = 2;
  int32 max_bytes = 3;   // 默认 2MiB，上限 2MiB
}

message FileReadResult {
  string request_id = 1;
  string path = 2;
  bytes data = 3;        // UTF-8 文本；二进制/非 UTF-8/超限时为空
  string sha256 = 4;
  int64 size = 5;
  bool truncated = 6;    // 超过 max_bytes 只返回 size
  string encoding = 7;   // utf-8 / utf-8-bom / non-utf8
  bool has_bom = 8;
  bool binary = 9;       // 前 8KiB 含 NUL 或非 UTF-8
  bool crlf = 10;
  string error = 11;
  string error_code = 12;
}
```

- 读取失败 `error_code`：`not_found`、`path_not_allowed`、`files_disabled`、`invalid_request`、`internal`。
- 只读判定：`truncated || binary || encoding == "non-utf8"`。

### 4.5 上传元数据与结果

M3.0b 起 `FileUploadChunk` 只作为控制流上的**元数据帧**，不携带数据：

```proto
message FileUploadChunk {
  string transfer_id = 1;
  int32 sequence = 2;      // 固定 0
  bytes data = 3;          // 空（兼容旧控制流上传）
  bool eof = 4;            // false（兼容旧控制流上传）
  string path = 5;
  string expected_sha256 = 6; // 兼容旧控制流：EOF 帧携带内容哈希
  bool overwrite = 7;         // 覆盖写入，始终使用临时文件 + 原子替换
  string base_sha256 = 8;     // 在线编辑的乐观锁基线；与磁盘不一致返回 file_conflict
}
```

- 数据与 EOF 走 bulk `stream_type=2`：`DATA` 帧承载字节，`END{sha256,total_bytes}` 表示结束。
- 代理按 `sequence` 顺序写入临时文件；`END` 时校验总长度与 SHA-256，再原子替换目标文件。
- `base_sha256` 非空时，代理在开始接收与落盘前各校验一次目标文件哈希，避免并发编辑覆盖。
- 代理通过控制流返回 `FileOpResult`（最终结果），新增 `error_code` 字段；`success=false` 时面板按 code 映射：
  `file_exists`、`file_conflict`、`read_only`、`files_disabled`、`internal`。
- 面板中止上传时发送 bulk `ERROR{code="cancelled"}`，代理删除临时文件。

### 4.6 自更新（M3.1）

```proto
message AgentUpdate {
  string release_id = 1;
  string version = 2;
  string platform = 3;
  string arch = 4;
  string sha256 = 5;
  int64 size = 6;
  string download_url = 7;
  string signature = 8;   // base64(DER)，ECDSA P-256 over UTF-8(manifest)
  string manifest = 9;    // {"version","platform","arch","sha256","size"}
}

message AgentUpdateResult {
  string release_id = 1;
  bool success = 2;
  string error = 3;
  string error_code = 4;
}
```

- 公钥由 `SessionAck.update_public_key` 下发（SPKI DER 的 base64）。
- Agent 必须先验签，再把 `manifest` 与消息字段（version/platform/arch/sha256/size）逐项比对；不一致即 `signature_invalid`。
- 下载后校验长度与 SHA-256；`download_failed`、`signature_invalid`、`platform_mismatch`、`update_key_missing`、`update_key_invalid`、`update_failed` 均回报失败并继续运行旧版本。
- 成功以重连后的 `SessionHello.agent_version` 等于目标版本确认；同一目标只允许一个在途更新。
- Linux：原子替换后 `exec` 新版本，并由独立 `update-watch` 观察 30 秒；服务未保持运行则恢复 `.bak` 并重启旧版本。
- Windows：helper 等待旧服务退出 → 备份 → 替换 → 启动并确认连续 5 秒运行；任一步失败恢复 `.bak` 并重启旧版本。

## 5. 错误码（Agent → 面板）

| code | 含义 | 可重试 |
|---|---|---|
| `invalid_request` | 参数/路径非法 | 否 |
| `path_not_allowed` | 不在根目录白名单 | 否 |
| `read_only` | 当前只读 | 否 |
| `files_disabled` / `terminal_disabled` | 能力关闭 | 否 |
| `file_exists` | 目标存在且未允许覆盖 | 否 |
| `file_conflict` | `expected_sha256` 不匹配 | 否 |
| `file_too_large` | 超过上限 | 否 |
| `not_found` | 目标不存在（文件读取） | 否 |
| `transfer_in_progress` | 同传输在途 | 是 |
| `command_unknown` | 动作不在白名单 | 否 |
| `command_duplicate` | 已执行，返回缓存结果 | 否 |
| `timeout` | 操作超时 | 是 |
| `cancelled` | 被取消 | 是 |
| `not_supported` | 平台不支持（如 Windows 容器） | 否 |
| `internal` | 未分类 | 是 |

面板必须按 `code` 映射，禁止匹配中文文案。

## 6. Bulk 流与信用流控（M3.0b）

### 6.1 帧

```proto
message BulkFrame {
  enum Kind { HELLO = 0; DATA = 1; CREDIT = 2; END = 3; ERROR = 4; }
  Kind kind = 1;
  string stream_id = 2;     // transfer_id / terminal_session_id / log_request_id
  uint32 stream_type = 3;   // 1=download, 2=upload, 3=terminal, 4=container_logs
  uint64 seq = 4;
  uint64 credit_bytes = 5;
  bytes payload = 6;        // DATA 时有效
  string sha256 = 7;        // END 时有效
  uint64 total_bytes = 8;   // END 时有效；下载的首个 DATA 也用作文件总长提示
  string error_code = 9;
  string error_message = 10;
  uint32 protocol_version = 11; // HELLO 时有效
}
```

- `HELLO`：Agent 建立 bulk 流后发送，携带 `protocol_version`。
- `DATA`：payload ≤ 256KiB；`seq` 单调递增；单条消息可被拆成多帧。
- `CREDIT`：授予对端可发送字节数；窗口按字节，不按帧。
- `END`：正常结束，下载/日志携带 `sha256` 与 `total_bytes`。
- `ERROR`：终止单个 stream，不影响其他 stream。

### 6.1a 控制流与 bulk 分工

| 操作 | 控制流 | bulk |
|---|---|---|
| 文件下载 | `FileDownloadRequest` | 代理 `DATA` → 面板，`END{sha256,total_bytes}` |
| 文件上传 | 元数据 `FileUploadChunk`（无数据）、最终 `FileOpResult` | 面板 `DATA` → 代理，`END{sha256,total_bytes}` |
| 终端 | `TerminalOpen/Resize/Close/TerminalClosed` | 输入与输出双向 `DATA`，`stream_type=3` |
| 容器日志 | `FetchContainerLogs` | 代理 `DATA` → 面板，`END{sha256,total_bytes}` |

- 面板先登记 bulk 流，再发控制打开消息；两路可能乱序，代理对上传/终端输入先建流并缓存，待元数据到达后按序补投。

### 6.2 信用

- 初始窗口 1MiB；消费端**实际写入/处理**超过 50% 后补授已消费字节数。
- 生产端不得发送超过剩余信用；违反即 `ERROR{code="credit_exceeded"}` 并断流。
- 下载/日志/终端输出由面板授予信用；上传/终端输入由 Agent 授予。
- 单 stream 30s 无信用且无数据 → `timeout`，发送 `ERROR`。

### 6.3 隔离

- bulk 流与 `Session` 控制流分开；bulk 阻塞不得影响命令、终端控制、心跳。
- 单服务器 bulk 并发：下载 2、上传 2、终端 8、日志 2。

## 7. 终端与文件帧格式

### 7.1 浏览器 ↔ 面板 WebSocket

- 二进制帧：首字节 `0x00` = 输入，`0x01` = 控制；其余为载荷。
- 控制帧载荷为 JSON：`{"type":"resize","cols":120,"rows":40}`。
- 文本帧：直接作为输入（兼容 xterm `onData`）。
- 单帧上限 1MiB；超限断开并记审计。

### 7.2 面板 ↔ Agent 终端

- M3.0a：`TerminalInput`/`TerminalOutput` 走控制流；单条 ≤64KiB。
- M3.0b：走 bulk `stream_type=3`；输入/输出各自独立信用窗口。
- 关闭：面板发 `TerminalClose`；Agent 回 `TerminalClosed{reason}`；录制由面板收尾。

## 8. 平台差异

### 8.1 Linux

- 服务库存/控制：systemd D-Bus；单元名白名单校验。
- 终端：`creack/pty`；shell 白名单 `auto/bash/sh/zsh/fish`。
- 文件：符号链接解析后必须在白名单根目录内；禁止 `/proc`、`/sys` 写操作。

### 8.2 Windows

- 服务库存/控制：SCM；服务名做字符白名单与长度校验。
- 终端：ConPTY（Win10 1809+）；shell 白名单 `auto/pwsh/powershell/cmd`。
- 文件：盘符、UNC、长路径、ADS、Junction、保留设备名校验；原子替换用 `MoveFileEx(MOVEFILE_REPLACE_EXISTING)`。
- 遥测：磁盘枚举 30s，跳过断连网络盘；`disk.Usage` 仅在卷列表变化时执行。
- 容器：`not_supported`。

## 9. 限额

| 项 | 值 |
|---|---|
| 出站控制队列 | 64 |
| 终端输入队列 | 64（满即丢并计数） |
| 上传队列 | 32 |
| 文件列表 | 1000 项 |
| 目录深度 | 64 |
| 路径长度 | 1024 |
| 单文件下载/上传 | 512MiB |
| 单文件编辑读取 | 2MiB |
| 自更新发行包 | 200MiB |
| 命令输出 | 1MiB（超出截断并标记） |
| 容器日志 | 1MiB |
| 终端并发 | 8 |
| 日志 tail | 1–5000 |
| 命令超时 | 60s（上限 600s） |
| 文件操作超时 | 300s（递归删除 600s） |
| 库存周期 | 30s |
| 遥测批量 | 5s |
| 环形缓冲 | 60s |

## 10. 版本与兼容

- `protocol_version` 随 `SessionHello` 上报；控制面拒绝低于 2 的 Agent（返回 `SessionTerminate{reason="unsupported_version"}`）。
- 破坏性变更只允许在 M3.0a 一次完成；之后新增字段必须可选且默认值安全。
- 能力列表：`telemetry`、`certificate-renew`、`session-control`、`inventory`、`terminal`、`files`、`bulk`（M3.0b 起）、`file-edit`、`self-update`（M3.1 起）。
- 控制面必须按能力决定是否下发对应请求；Agent 收到未声明能力的请求返回 `not_supported`。
