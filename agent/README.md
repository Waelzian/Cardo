# cardo-agent

Cardo 的 Go 代理，包含两种角色：

- **网关代理**（`--role gateway`）：运行在 APISIX 主机上，执行白名单插件安装/回滚与四层监听命令。
- **服务器 Agent**（`--role server`）：运行在被纳管服务器上，提供遥测、服务/容器库存、受控命令、文件传输与终端。

协议与行为契约见 [M3-Agent协议](../docs/M3-Agent协议.md)；范围与性能见 [M3-设计](../docs/M3-设计.md)。

## 构建

```powershell
pwsh tools/build-agent.ps1
# 或
$env:GOTOOLCHAIN='go1.25.5'; cd agent; go build -o bin/cardo-agent.exe ./cmd/cardo-agent
```

Linux：

```bash
cd agent
go build -o bin/cardo-agent ./cmd/cardo-agent
```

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

能力开关由控制面板下发：`read_only`、`files_enabled`、`terminal_enabled`。收到 `SessionAck` 前一律按只读处理。在线修改能力通过 `SessionConfigUpdate` 实时生效。

### 控制流与数据通道

M3.0b 起 `Session` 控制流只承载命令、终端打开/关闭、文件元数据与库存；文件块、终端字节、容器日志走独立的 `BulkSession`。数据通道按字节信用窗口流控（初始 1MiB、消费过半补授），断线后独立重连，不影响控制流；两端各自限制并发（下载 2 / 上传 2 / 终端 8 / 日志 2）。

调试时可设置 `CARDO_PPROF_ADDR=127.0.0.1:6060` 开启 pprof；生产默认关闭。

### 遥测与限制

- 1s 采集 CPU/内存/负载/网络/进程数，15s 采集磁盘与磁盘 IO（Windows 30s），5s 批量上报；断线时保留最近 60s 样本，上报失败不拆 Session。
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

`install.ps1` 解压目录内注册 Windows 服务 `CardoAgent`（默认 LocalSystem），数据目录 `C:\ProgramData\Cardo\Agent`；`uninstall.ps1` 保留数据目录，`-Purge` 一并删除。支持遥测、SCM 服务库存与启停、文件浏览/传输、ConPTY 终端与录制；**不支持容器管理**。自更新随 M3.1-F 交付。

## 网关代理

### 入网

在面板「插件包 → 网关代理」创建一次性 token，然后：

```powershell
cardo-agent enroll `
  --panel https://127.0.0.1:5443 `
  --token <token> `
  --name local-podman `
  --server-cert-sha256 <面板代理证书指纹> `
  --container cardo-apisix `
  --data-dir C:\ProgramData\Cardo\Agent
```

入网后写入 `agent.json`、`client.pem`、`client-key.pem`；证书 90 天，到期前自动续期。

### 运行

```powershell
cardo-agent run --data-dir C:\ProgramData\Cardo\Agent
```

网关代理只执行固定命令（`plugin.install/uninstall/rollback/verify/reload`、`stream.applyProfile/verify`、`status`），不提供任意 shell。配置修改前会备份 `config.yaml` 与受管插件文件，失败时恢复。

## 执行器

- `BundleInstaller`：面板生成，无代理时下载。
- `PodmanInstaller`：本阶段支持；通过 `podman cp/exec/restart` 写容器内插件目录与 `config.yaml`。
- Systemd/K8s：尚未实现；代理不会上报这些执行器。

## 注意

- APISIX 的 `plugins`/`stream_plugins` 是 **config.yaml 顶层键**；`extra_lua_path` 在 `apisix` 下。
- 插件变更使用 restart 以确保新 Lua 被加载；stream 监听使用 reload。
- 网关代理不持有 APISIX Admin/Viewer key。
- 服务器 Agent 不提供任意 shell；服务动作走 systemd D-Bus / Windows SCM，容器动作走固定 argv。
