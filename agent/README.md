# cardo-agent

Cardo 的 Go 代理，包含两种角色：

- **网关代理**（`--role gateway`）：运行在 APISIX 主机上，执行白名单插件安装/回滚与四层监听命令。
- **服务器 Agent**（`--role server`）：运行在被纳管服务器上，提供遥测、服务/容器库存、受控命令、文件传输与终端。

协议定义在 [`proto/cardo/agent/v1/agent.proto`](../proto/cardo/agent/v1/agent.proto)；示例配置见 [`deploy/agent/cardo-agent.example.json`](../deploy/agent/cardo-agent.example.json)。

## 构建

```bash
cd agent
go build -o bin/cardo-agent ./cmd/cardo-agent
```

Windows 产物后缀改为 `.exe`；Go 版本要求见 `agent/go.mod`。

## 服务器 Agent 入网

在面板「服务器 → 生成入网命令」创建一次性 token，然后：

```bash
cardo-agent enroll \
  --role server \
  --panel https://<面板地址>:5443 \
  --token <token> \
  --server-cert-sha256 <面板代理证书指纹> \
  --data-dir /var/lib/cardo-agent
```

入网后写入 `agent.json`、`client.pem`、`client-key.pem`、`ca.pem`；证书 30 天，到期前自动续期。

## 服务器 Agent 运行

```bash
cardo-agent run --data-dir /var/lib/cardo-agent
```

能力开关由控制面板下发：`read_only`、`files_enabled`、`terminal_enabled`。收到 `SessionAck` 前一律按只读处理。在线修改能力通过 `SessionConfigUpdate` 实时生效。`read_only` 在代理侧强制执行：拒绝文件写入、容器变更、应用部署、自更新、定时任务修改、终端打开与网关配置/插件写操作并返回 `read_only`；只读查询、列表与文件读取不受影响。

代理在握手与遥测中只上报实际探测到的能力（`capabilities`）：`systemd` / `cron` 依赖可用的 D-Bus 与可写 `/etc/cron.d`，`container-ops` / `app-deploy` 依赖可连接的 Docker Engine，`process-deploy` 依赖 Linux root + systemd 或 Windows 管理员权限。缺失能力不会广告，控制面据此禁用入口并显示原因码与修复建议。服务器 Agent 同时自动探测并分类上报多网卡地址（`lan` / `tunnel` / `public`），供控制面在异构网络拓扑下识别可达端点。

### 控制流与数据通道

`Session` 控制流只承载命令、终端打开/关闭、文件元数据与库存；文件块、终端字节、容器日志走独立的 `BulkSession`。数据通道按字节信用窗口流控（初始 1MiB、消费过半补授），断线后独立重连，不影响控制流；两端各自限制并发（下载 2 / 上传 2 / 终端 8 / 日志 2）。

调试时可设置 `CARDO_PPROF_ADDR=127.0.0.1:6060` 开启 pprof；生产默认关闭。

### 遥测与限制

- 采集/上报策略由服务端 `SessionAck` 与 `TelemetryPolicy` 下发：默认 15 秒采样与上报，详情页查看时 1 秒采样租约，租约到期自动回退；磁盘与磁盘 IO 按 15s（Windows 30s）采集。服务端成功持久化后才确认已收样本序号，失败返回 `retry`，代理保留未确认样本并重试；超出服务端时间窗口的样本被丢弃且不再重传（服务端计入 `clock_skew`）。断线时保留最多 300 个样本，按服务端确认序号移除；在线状态由 `SessionHeartbeat` 独立维持。
- 容器日志单次超过 1MiB 时以 `truncated` 错误帧结束，并在结果中显式标记截断，不伪装正常结束。
- 终端并发 8、命令并发 2、命令输出 1MiB 截断、命令结果缓存 10 分钟；文件列表 10s、文件操作 300s（递归 600s）、容器日志 30s 超时。
- 终端行列会夹取到 20–500 / 5–200；输入队列满时丢弃并回报 `TerminalInputDropped`。

### Linux

```bash
sudo install -m 0755 bin/cardo-agent /usr/local/bin/cardo-agent
sudo tee /etc/systemd/system/cardo-agent.service >/dev/null <<'EOF'
[Unit]
Description=Cardo Server Agent
After=network-online.target

[Service]
ExecStart=/usr/local/bin/cardo-agent run --data-dir /var/lib/cardo-agent
Restart=always
RestartSec=5

[Install]
WantedBy=multi-user.target
EOF
sudo systemctl enable --now cardo-agent
```

文件访问边界由数据目录配置中的根目录白名单决定；默认空 = 不可访问。Agent 以系统权限运行，必须显式配置允许的根目录：

```bash
# Linux/macOS 用 : 分隔，Windows 用 ; 分隔
CARDO_FILES_ROOTS=/srv/files:/var/log cardo-agent run --data-dir /var/lib/cardo-agent
```

也可以在 `agent.json` 里写 `"filesRoots": ["/srv/files"]`；环境变量在同名配置上覆盖。

### Windows

```powershell
# 解压后以管理员身份执行；FilesRoots 为空时拒绝所有文件访问
.\install.ps1 -Panel https://<面板地址>:5443 -Token <token> -ServerCertSha256 <指纹> `
    -FilesRoots 'D:\srv\files', 'C:\Logs'
```

`install.ps1` 解压目录内注册 Windows 服务 `CardoAgent`（默认 LocalSystem），数据目录 `C:\ProgramData\Cardo\Agent`；`uninstall.ps1` 保留数据目录，`-Purge` 一并删除。支持遥测、SCM 服务库存与启停、文件浏览/传输、ConPTY 终端与录制；**不支持容器管理**。自更新由控制面板下发签名任务，代理校验清单签名与哈希后替换并重启。

## 网关代理

### 运行时探测与诊断

代理按显式 `--runtime` → `container.podman` → `container.docker` 的顺序探测，只有找到可检查的 APISIX 容器才会入网。入网前或排障时运行：

```bash
cardo-agent doctor --container cardo-apisix --stream-port-range 9300-9399
```

输出运行时是否可用、原因码（`runtime_missing`、`container_not_running`、`plugins_read_only` 等）、配置/插件目录可写性、支持的操作、已发布端口映射与 APISIX 版本。加 `--json` 输出能力清单原文。已有 `agent.json` 时自动读取其中的运行时与证书信息。

### 入网

在面板「插件包 → 网关代理」创建一次性 token（可选择绑定实例），然后：

```powershell
cardo-agent enroll `
  --panel https://127.0.0.1:5443 `
  --token <token> `
  --name local-podman `
  --server-cert-sha256 <面板代理证书指纹> `
  --runtime container.podman `
  --instance <实例 ID> `
  --stream-port-range 9300-9399 `
  --container cardo-apisix `
  --data-dir C:\ProgramData\Cardo\Agent
```

`--runtime` 留空自动探测；`--instance` 留空时仅在部署只有一个未绑定实例时自动绑定。入网响应会带回实例 ID 与端口段，写入 `agent.json`。

入网后写入 `agent.json`、`client.pem`、`client-key.pem`、`ca.pem`；证书 90 天，剩余寿命低于 1/3 时代理自动续期（启动时与每 6 小时检查，失败按 5 秒到 5 分钟指数退避），新证书立即用于后续握手。

### 运行

```powershell
cardo-agent run --data-dir C:\ProgramData\Cardo\Agent
```

容器或自动化场景可启用 `--auto-enroll`（或设置 `CARDO_AUTO_ENROLL=1`）：当数据目录下尚未生成 `agent.json` 时，代理自动读取 `CARDO_PANEL_URL`、`CARDO_ENROLL_TOKEN`、`CARDO_AGENT_NAME`、`CARDO_ROLE`、`CARDO_RUNTIME`、`CARDO_CONTAINER`、`CARDO_STREAM_PORT_RANGE`、`CARDO_SERVER_CERT_SHA256` 与 `CARDO_GATEWAY_INSTANCE_ID` 完成一次性入网并立即进入运行；镜像可由仓库根目录构建：`docker build -f deploy/images/agent.Dockerfile .`。

网关代理与服务器代理通过 gRPC `AgentControl` 连接面板（网关使用 `roles=["gateway"]`；服务器协商 `protocolVersion=4`，在 `Session` 上发送 `SessionHeartbeat` 并结构化上报能力清单）；`/agent/v1` 仅保留一次性入网与插件包下载，遥测采集策略由 `SessionAck` 与 `TelemetryPolicy` 下发（默认 15 秒，查看租约 1 秒）。

网关代理只执行固定命令（`plugin.install/uninstall/rollback/verify/reload`、`stream.applyProfile/verify`、`status`）以及反向中继即时命令（`apisix.admin`、`apisix.metrics`、`network.probe`），不提供任意 shell。配置修改前会备份 `config.yaml` 与受管插件文件，失败时恢复。

### 反向中继通信（`agent-relay://<agentId>`）

当网关位于 NAT、隧道或仅允许出站的防火墙后时，面板中的 `Admin URL` 仍保持 `http://` 或 `https://` 作为离线回退；只要实例绑定的 `cardo-agent` 在线，控制面（`GatewayAdminEndpointSelector`）会自动优先经双向 gRPC `Session` 以内部协议 `agent-relay://<agentId>` 转发即时命令，无需入站暴露 APISIX Admin API：

- `apisix.admin`：仅允许 `apisix/admin/` 前缀路径；代理处于 `read_only` 模式时拒绝写方法（`PUT/POST/PATCH/DELETE`）并返回 `read_only`。
- `apisix.metrics`：由代理就近抓取本地 APISIX `/apisix/prometheus/metrics` 并回传控制面。
- `network.probe`：在网关节点侧探测目标 `host:port` TCP 连通性与耗时，用于发布前预检。

### 协议生命周期与重连

- 面板支持按命令类别并发槽（安装 / 观测 / 重载各 1）；命令以服务端命令 ID 作为幂等键。
- 数据目录持久化 `command-cache.json`（最近 64 条命令结果）与 `events.json`（最近 200 条事件）；断线重连后补发未确认结果和事件摘要，重复命令直接返回缓存结果，不重复执行安装。
- 收到 `SessionTerminate{reason:"revoked"}` 或 gRPC `Unauthenticated` 时，代理停止重连并以退出码 0 退出。
- 面板「排空」后代理停止领取新命令，等待当前命令完成并回报结果，再以退出码 0 退出；面板状态显示 `draining` 并提示可安全重启。
- 心跳携带结构化的 `lastError{code,message,at}`；面板展示原因码而不是只显示离线。
- 证书续期统一调用 `RenewCertificate` RPC，独立于遥测上报按 6 小时检查、失败按 5 秒到 5 分钟退避；成功后续期证书原子写入磁盘并触发重新握手，旧序列由服务端保留 24 小时过渡。服务器代理在剩余寿命低于 7 天时续期；网关代理在剩余寿命低于 1/3 时续期。

### 端口段

四层监听端口必须在实例声明的端口段内，且编排已把整段发布到宿主。代理只改写 `config.yaml` 并 reload，**不会重建容器**；端口未发布时返回 `port_not_published` 并附缺失端口与已发布集合。只读实例返回 `plugins_read_only`/`config_read_only`，不会尝试提权。

### 受管覆盖

代理在数据目录维护 `managed-overlay.json`，记录本代理安装的第三方插件与四层监听。应用商店重写基础 `config.yaml` 后，心跳检测到配置哈希变化会自动：

1. 重新写入 `extra_lua_path` 与受管插件清单；
2. 恢复四层监听段；
3. restart 容器并更新 overlay 哈希。

只读实例没有 `config.write` 能力，代理会跳过覆盖同步，不影响 Admin API 能力。

## 执行器

- `container.podman`：通过 `podman cp/exec/restart` 操作 APISIX 容器。
- `container.docker`：同一套固定 argv，二进制换成 `docker`（`--runtime container.docker` 或自动探测）。
- 当前不提供 `host.systemd` 与 Kubernetes 运行时；代理不会上报这些运行时，能力清单只列探测过的容器提供者。

能力清单 v2 同时上报 `paths`、`writable`、`operations`、`limits.streamListenerRange` 与 `observed.portMappings`；面板按 `operations` 过滤命令，不再按平台字面量猜测。控制面保留最近一份有效网关能力清单，解析失败或超出大小上限的上报被拒绝并返回 `manifest_invalid`/`manifest_too_large`，能力矩阵附带 `observedAt`、`agentLastSeenAt`、`stale` 与 `manifestError`。代理的路径可写性与端口发布判断基于实际挂载和运行时信息，不做写入试探。

## 注意

- APISIX 的 `plugins`/`stream_plugins` 是 **config.yaml 顶层键**；`extra_lua_path` 在 `apisix` 下。
- 插件变更使用 restart 以确保新 Lua 被加载；stream 监听使用 reload。
- 网关代理不持有 APISIX Admin/Viewer key。
- 服务器 Agent 不提供任意 shell；服务动作走 systemd D-Bus / Windows SCM，容器动作走固定 argv。
