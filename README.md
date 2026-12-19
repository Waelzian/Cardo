# Cardo

Cardo is an infrastructure management platform built around a node pool and an
app store. The control plane, Cardo IdP and the APISIX data plane run as
independent processes.

Cardo 是基础设施纳管平台：以节点池与应用商店纳管服务器、容器与业务应用；控制面、身份服务与网关数据面独立运行。

## 架构概览

| 平面 | 职责 |
|---|---|
| 控制面 `Cardo.Host` | 面板 BFF、身份代理、网关声明与编译/发布/漂移收敛、服务器与容器管理、应用商店、证书、可观测性聚合 |
| 身份面 `Cardo.IdpHost` | OIDC、登录与授权、MFA/WebAuthn、令牌签发、用户/角色/客户端管理、内部令牌解析 |
| 代理面 `cardo-agent` | 网关 Agent 与服务器 Agent；运行时探测、固定操作执行、遥测/文件/终端/容器命令、证书续期与撤销退出 |
| 数据面 APISIX | 路由、上游、插件、四层监听、指标暴露与日志投递 |
| 编排面 `deploy/` | compose 剖面、APISIX 配置与插件、Cardo Observer、镜像构建与示例 |

核心模型以**网关部署**（控制单元）和**网关实例**（运行单元，携带端点、端口段与运行时绑定）为中心；控制环为“声明 → 编译/计划 → 预检 → 执行 → 验证 → 观测 → 漂移 → 收敛”。插件安装、四层监听、证书推送与配置发布按实例执行并汇总状态；代理只上报探测到的能力，控制面按能力决定操作可用性并返回原因码与修复建议。

### 组件边界

| 类别 | 组件 | 归属 |
|---|---|---|
| 平台底座 | `Cardo.Host`、PostgreSQL、Redis、`Cardo.IdpHost`、密钥环与 break-glass | 由平台安装与部署编排管理，不进入应用商店 |
| 平台运行面 | 托管 APISIX 网关 | 由网关部署/实例模型管理；内置 APISIX 应用包仅作为节点安装载体 |
| 工作负载 | 应用商店中的普通应用 | 由应用商店部署、升级、回滚与审批 |

- 主 IdP 是面板登录与网关 `cardo-auth` 的内部身份依赖，当前为单实例身份服务，不提供面向非网关第三方的通用令牌校验；不作为内置应用包发布。
- 托管 APISIX 的产品入口是网关部署与实例，不是普通应用；应用商店只承担把 APISIX 运行时安装到节点的交付通道。

## 仓库结构

| 路径 | 内容 |
|---|---|
| `src/` | .NET 控制面与身份服务：`Cardo.Host`（控制面/面板 BFF/Agent 接入）、`Cardo.IdpHost`（OIDC 身份服务）、`Cardo.Identity`、`Cardo.Platform`、`Cardo.AgentProtocol`（统一 Agent gRPC 协议契约）、`Cardo.ServerControl`、`Cardo.Apps`、`Cardo.GatewayControl`、`Cardo.Certificates`、`Cardo.Observability`、`Cardo.Data`、`Cardo.Shared` |
| `agent/` | 节点与网关 Agent（Go） |
| `observer/` | 轻量观测网关（`cmd/observe-gateway`）与全栈模拟数据发生器（`cmd/sample-gen`，Go） |
| `web/` | 面板与门户前端（React + TypeScript + Vite） |
| `proto/` | Agent gRPC 协议定义 |
| `deploy/` | 本地与部署编排：compose（含 `observer.yaml`、`ebpf-flow.yaml`）、APISIX、Victoria* 与 Beyla eBPF 配置（`deploy/observer/`）、HAProxy 与镜像构建文件 |
| `samples/` | 示例上游、插件与应用包（`samples/windows/` 为可选 PowerShell 样例） |
| `tools/` | 跨平台工具项目：CLI、数据库迁移、插件打包、种子数据、行数治理（`Cardo.ArchCheck`） |
| `AGENTS.md` | 项目开发契约（强制） |

## 环境要求

- .NET SDK 10.0.402（见 `global.json`，允许 `latestFeature` 前滚）
- Go 1.25+
- Node.js 20.19+ 或 22.12+，npm 10+
- Podman 或 Docker（含 compose）用于本地依赖服务

## 构建与检查

```bash
# .NET 控制面与工具（单进程参数；不并行启动多个构建进程）
DOTNET_CLI_USE_MSBUILD_SERVER=0 dotnet build Cardo.slnx \
  --disable-build-servers -m:1 -nodeReuse:false -p:UseSharedCompilation=false

# 节点 Agent 与观测网关
cd agent && go build ./...
cd ../observer && go vet ./... && go build ./...

# 面板与门户
cd web && npm ci && npm run build

# 行数治理检查（.cs ≤300 行、.tsx ≤250 行、.ts ≤300 行）
dotnet run --project tools/Cardo.ArchCheck -- .
```

`Cardo.ArchCheck` 默认扫描仓库根目录，忽略 `.git/.mimosa/.zcode/bin/obj/node_modules/dist/wwwroot`，`.cs` 额外忽略 `Migrations/`；超出阈值时输出 `路径:行数 (上限 N)` 并以非零码退出。

前端开发服务器：`npm run dev:panel`、`npm run dev:portal`。

依赖安全扫描：

```bash
dotnet list Cardo.slnx package --vulnerable --include-transitive
```

## 本地运行

依赖服务定义在 `deploy/compose/`，口令与密钥放在本机 `deploy/secrets/cardo.env`（该目录已被 `.gitignore` 忽略，不提交）。首次使用先由内置工具生成完整环境文件并加载：

```bash
dotnet run --project tools/Cardo.Cli -- bootstrap --out deploy/secrets
set -a; . deploy/secrets/cardo.env; set +a

docker compose --env-file deploy/secrets/cardo.env \
  -f deploy/compose/postgres.yaml \
  -f deploy/compose/redis.yaml \
  -f deploy/compose/mailpit.yaml \
  -f deploy/compose/observer.yaml \
  -f deploy/compose/apisix.yaml \
  -f deploy/compose/apisix-b.yaml up -d --build
```

- Postgres 首次初始化会创建 `cardo` 与 `cardo_idp`；已有数据卷时需手工执行 `CREATE DATABASE cardo_idp OWNER cardo`。
- 本地 etcd **不启用鉴权**，只挂在 compose 内部网络，不发布宿主端口。不要直接套用此配置到生产：APISIX 3.21 的 etcd 客户端在 worker 重启时会在 `init_worker` 中刷新 JWT，与 cosocket 上下文冲突并导致 worker 循环崩溃。生产请使用经过验证的 etcd 鉴权/TLS 方案（`deploy/images/etcd-auth.Dockerfile` 提供带 shell 的一次性初始化容器素材，默认编排不引用）。
- APISIX 容器内存 512MiB，配置固定 `nginx_config.worker_processes: 2`；不要改回 `auto`，否则会按宿主 CPU 数启动 worker 并触发 OOM/重启循环。
- Cardo Observer 是唯一观测底座：VictoriaMetrics / VictoriaLogs / VictoriaTraces / vmalert / observe-gateway；网关日志与服务器遥测通过 observe-gateway 写入，控制面经 `/query/*` 查询。
- Mailpit 提供本地 SMTP（`127.0.0.1:1025`）与收件箱（`http://localhost:8025`）。
- `apisix.yaml` / `apisix-b.yaml` 是**演示实例**：配置以只读方式挂载，内置 `cardo-auth` 与 `cardo-auth-logger`，但**不支持**面板下发插件包或改写四层监听。需要这些能力时使用下文的 `gateway-managed` 剖面。

网关端口（仅绑定回环）：

| 端口 | 用途 |
|---|---|
| `9080` / `9081` | HTTP 数据面（A / B） |
| `9443` / `9444` | HTTPS 数据面（A / B） |
| `9180` / `9181` | Admin API（A / B；B 容器内为 9180） |
| `9091` / `9191` | APISIX 指标端点（A / B；B 容器内为 9091） |
| `9100` / `9101` | 四层监听示例（A / B） |
| `9090` / `9092` | APISIX Control API，仅容器内 `127.0.0.1`，不发布 |
| `9280` / `9543` / `9281` / `9291` | 可管理实例的 HTTP / HTTPS / Admin / 指标 |
| `9300-9399` | 可管理实例的四层端口段（容器端口即宿主端口） |

Compose 宿主机绑定地址与端口均支持通过环境变量覆盖（默认值保持不变）：

| 变量 | 默认值 | 说明 |
|---|---|---|
| `CARDO_BIND_IP` / `CARDO_AGENT_BIND_IP` | `127.0.0.1` / `0.0.0.0` | Postgres、Redis、Mailpit、IdP、Host 控制面与 Agent 监听绑定地址 |
| `POSTGRES_PORT` / `REDIS_PORT` | `5432` / `6379` | Postgres 与 Redis 宿主机端口 |
| `MAILPIT_SMTP_PORT` / `MAILPIT_UI_PORT` | `1025` / `8025` | Mailpit SMTP 与 Web UI 端口 |
| `CARDO_HOST_PORT` / `CARDO_AGENT_PORT` / `CARDO_IDP_PORT` | `5080` / `5443` / `5081` | `platform.yaml` 发布的 Host、Agent gRPC 与 IdP 端口 |
| `GATEWAY_BIND_IP` / `APISIX_*_PORT` / `GATEWAY_MANAGED_*` | `127.0.0.1` / 原端口 | 网关演示实例与 `gateway-managed` 的宿主绑定与端口/端口段 |

### 平台底座容器编排（platform.yaml）

`Cardo.Host` 与 `Cardo.IdpHost` 属于平台底座（不进入应用商店），可通过 `deploy/compose/platform.yaml` 与基础依赖编排组合部署；非 Development 模式需准备 Data Protection 与 Agent TLS 证书（默认挂载 `deploy/secrets/certs` 至 `/run/cardo/certs`）：

```bash
docker compose --env-file deploy/secrets/cardo.env \
  -f deploy/compose/postgres.yaml \
  -f deploy/compose/redis.yaml \
  -f deploy/compose/observer.yaml \
  -f deploy/compose/platform.yaml up -d --build
```

### 可管理网关实例（gateway-managed）

演示实例的配置与插件目录只读；需要面板下发插件包或改写四层监听时，先确认主编排已启动（提供 `cardo` 网络以及 Redis/Observer），再启动可管理剖面：

```bash
docker compose --env-file deploy/secrets/cardo.env \
  -f deploy/compose/gateway-managed.yaml up -d --build
```

- 配置与插件目录可写：`deploy/compose/managed/apisix/config.yaml` 与 `deploy/compose/managed/apisix/cardo/`。
- 使用独立 etcd（`cardo-managed-etcd`）与独立服务名（`etcd-managed` / `apisix-managed`），与演示实例不共享配置且可同时运行；共享主编排的 `cardo` 网络以访问 Redis/Observer；编排已发布 `9300-9399` 整段端口。
- 在面板为部署新增实例（端口段填 `9300-9399`），生成入网码后在网关主机执行：

```bash
cardo-agent doctor --container cardo-apisix-managed --stream-port-range 9300-9399
cardo-agent enroll --panel https://<面板地址>:5443 --token <token> \
  --name managed-docker --runtime container.docker \
  --container cardo-apisix-managed --stream-port-range 9300-9399
```

- 端口段未发布时四层监听预检返回 `port_not_published`；只读实例返回 `plugins_read_only`/`config_read_only`，面板会禁用对应操作并显示原因码。
- **反向中继通信（`agent-relay://<agentId>`）**：`Admin URL` 仍填写 `http://` 或 `https://` 地址作为离线回退；当实例绑定的 `cardo-agent` 在线时，`GatewayAdminEndpointSelector` 会自动优先经双向 gRPC `Session` 使用 `agent-relay://<agentId>` 转发即时命令 `apisix.admin`、`apisix.metrics` 与 `network.probe`，穿透 NAT、隧道或仅允许出站的防火墙，无需手工修改 URL。

### 本地模拟真实环境

本地模拟环境由容器编排启动 Cardo 平台底座（PostgreSQL、Redis、Mailpit、Cardo Observer、`Cardo.Host` 与 `Cardo.IdpHost`）及 ACME Mock、Linux eBPF 流量采集；随后在本机运行服务器 Agent 入网，托管 APISIX 与所需监控由应用商店编辑部署。本机 Agent 数据目录与文件沙箱统一置于 `.local-sim/`（已被 `.gitignore` 忽略）。

1. 生成环境文件与证书：

```bash
dotnet run --project tools/Cardo.Cli -- bootstrap --out deploy/secrets
mkdir -p deploy/secrets/certs
dotnet dev-certs https --export-path deploy/secrets/certs/dataprotection.pfx --password "<证书口令>"
dotnet dev-certs https --export-path deploy/secrets/certs/agent.pfx --password "<Agent 证书口令>"
```

在 `deploy/secrets/cardo.env` 中补充/覆盖本地容器编排所需变量（文件权限保持 `0600`）：

- `ASPNETCORE_ENVIRONMENT=Development`（本机回环 HTTP；非 Development 要求 https origin）。
- `CARDO_BIND_IP=127.0.0.1`、`CARDO_AGENT_BIND_IP=0.0.0.0`。
- `Idp__InternalUrl=http://cardo-idp:5081`、`Gateway__CardoAuth__ResolveUrl=http://cardo-idp:5081/api/internal/tokens/resolve`。
- `Server__Agents__PublicUrl=https://localhost:5443`、`Gateway__PluginAgents__PublicUrl=https://172.17.0.1:5443`（Linux Docker 默认宿主网桥地址；其他平台改为宿主网关地址，供 sidecar 容器访问面板）。
- `DataProtection__CertificatePassword`、`Platform__AgentCertificatePassword` 与上述证书口令一致。

2. 编排启动平台底座、Observer、eBPF 与 ACME Mock：

```bash
set -a; . deploy/secrets/cardo.env; set +a
docker compose --env-file deploy/secrets/cardo.env \
  -f deploy/compose/postgres.yaml \
  -f deploy/compose/redis.yaml \
  -f deploy/compose/mailpit.yaml \
  -f deploy/compose/observer.yaml \
  -f deploy/compose/platform.yaml \
  -f deploy/compose/ebpf-flow.yaml up -d --build
docker compose --env-file deploy/secrets/cardo.env \
  -f deploy/compose/m25.yaml --profile acme-mock up -d --build
```

3. 准备应用商店安装 APISIX 所需的 sidecar 镜像与共享网络：

```bash
docker build -f deploy/images/agent.Dockerfile -t cardo-agent:latest .
docker network create cardo-deps
docker network create cardo-apps
docker network connect --alias redis cardo-deps cardo-redis
docker network connect --alias redis cardo-apps cardo-redis
docker network connect cardo-deps cardo-idp
docker network connect cardo-apps cardo-idp
docker network connect --alias observe-gateway cardo-deps cardo-observe-gateway
docker network connect --alias observe-gateway cardo-apps cardo-observe-gateway
```

- 内置 APISIX 应用包声明 `cardo-deps` 网络并由 Server Agent 拉起 `cardo-agent:latest` sidecar 自动入网；`cardo-apps` 为应用共享网络。
- 面板地址 `http://localhost:5080`（IdP `http://localhost:5081`，Mailpit 收件箱 `http://localhost:8025`）。首次访问完成初始化向导，SMTP 主机填 `mailpit`、端口 `1025`（容器内可达，无认证无 TLS）；管理员完成 MFA 后创建服务器并生成一次性入网 token。
- 服务器默认是只读且关闭文件管理/终端。需要在面板服务器详情中编辑服务器，开启「文件管理」（以及按需开启「终端」）并关闭「只读」；同时运行 Agent 时必须通过 `CARDO_FILES_ROOTS` 指定文件白名单根目录，否则文件页签会提示节点未开启文件能力。文件页签内的「打开服务器设置」可直接跳到编辑弹窗。

4. 构建并运行本地服务器 Agent：

```bash
cd agent && go build -o bin/cardo-agent ./cmd/cardo-agent && cd ..
mkdir -p .local-sim/files-sandbox .local-sim/apps
CARDO_FILES_ROOTS="$PWD/.local-sim/files-sandbox" CARDO_APP_DATA_ROOT="$PWD/.local-sim/apps" \
  agent/bin/cardo-agent enroll --role server --panel https://localhost:5443 \
  --token "<token>" --server-cert-sha256 "<面板证书指纹>" --name cardo-sim-app \
  --data-dir .local-sim/agents/sim-node-app
CARDO_FILES_ROOTS="$PWD/.local-sim/files-sandbox" CARDO_APP_DATA_ROOT="$PWD/.local-sim/apps" \
  agent/bin/cardo-agent run --data-dir .local-sim/agents/sim-node-app
```

5. 在面板应用商店编辑部署内置 `etcd` 与 `APISIX` 及其所需监控：

- APISIX 应用包需填写 `adminKey`、`viewerKey` 与 `hostGateway`（本地可填 `172.17.0.1`）等参数；`etcdHost` 填 etcd 应用部署在 `cardo-apps` 网络上的共享别名。
- Observer 已随平台底座启动，eBPF 发现端口包含内置 APISIX 宿主端口 `19080/19180/19091/19100/19443`；网关指标、日志、链路与告警自动接入。
- ACME Mock 在 `cardo` 网络内可由 `Cardo.Host` 经 `https://pebble:14000/dir`（管理接口 `https://pebble:15000`）、`http://dns-mock:8080` 与 `http://challtestsrv:8055` 访问。
- 停止时先停 Agent，再对上述两套编排使用相同 `-f` 列表执行 `down`，最后关闭 Docker 服务。

### 网关接入（内置 APISIX 应用）

托管 APISIX 以网关部署/实例模型为产品入口。内置 APISIX 应用包仅作为把运行时安装到节点的交付载体，部署完成后网关模块自动登记：

| 端口 | 用途 |
|---|---|
| `19080` | HTTP 数据面 |
| `19180` | Admin API（`allow_admin` 只允许回环与私网；公网节点需配合主机防火墙） |
| `19091` | APISIX 指标端点（`/apisix/prometheus/metrics`） |
| `19100` | 四层监听端口（容器内 9100） |
| `19443` | HTTPS 数据面（容器内 9443） |

- 实例列表出现 `default` 实例及 admin/metrics/http 端点；`agent.mode=sidecar` 时由宿主节点上的 Server Agent 自动拉起 `cardo-app-<id>-agent`（使用 `Gateway__PluginAgents__SidecarImage`，默认 `cardo-agent:latest`）并通过 `CARDO_AUTO_ENROLL=1` 自动完成入网。
- 若宿主机尚未构建 `cardo-agent:latest`、节点离线或为只读模式，可在实例列表点击「重试自动入网」或「生成入网命令」兜底；`agent.mode=none` 时仅保留 Admin API 能力。
- 应用清单声明 `apisix-plugins` 卷与可写 `config.yaml`。应用重部署会重写基础配置，网关 Agent 检测到配置哈希变化后自动重新应用第三方插件与四层监听。
- `agent.mode=sidecar` 已启用自动入网；应用停止时自动暂停/清理 sidecar 容器，卸载应用时同步清理容器与数据卷。
- APISIX 应用包必须声明 metrics/stream 端口与可写配置才能使用网关增强能力；未声明的应用包需升级后重新部署。

启动服务（`ASPNETCORE_ENVIRONMENT=Development` 时密钥环与非开发证书要求放宽）：

```bash
set -a; . deploy/secrets/cardo.env; set +a
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Cardo.Host    # http://localhost:5080
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Cardo.IdpHost # http://localhost:5081
```

`Cardo.IdpHost` 是平台身份面底座，由部署编排或本机进程管理，不属于应用商店；当前只服务面板 OIDC 登录与网关内部令牌解析，未启用多节点部署。

面板从 `web/dist/panel` 托管，启动前先完成上面的前端构建。首次访问 `http://localhost:5080` 进入初始化向导，创建管理员并配置 SMTP（本地填 `127.0.0.1:1025`，无认证、无 TLS）。

应用侧环境变量（Windows 用 `$env:NAME="value"` 逐个设置）：

| 变量 | 说明 |
|---|---|
| `ConnectionStrings__Default` / `ConnectionStrings__Idp` | 控制库与身份库连接串，含口令 |
| `DataProtection__KeysPath` | 可持久化密钥环目录，默认落在用户本地数据目录 |
| `DataProtection__CertificatePath` / `DataProtection__CertificatePassword` | 非 Development 必填；用于证书保护 Data Protection 密钥环 |
| `Platform__ListenAddress` / `Platform__ListenPort` | 控制面 HTTP 监听，默认 `localhost:5080` |
| `Platform__AgentListenAddress` / `Platform__AgentListenPort` | 代理 gRPC 监听，默认 `127.0.0.1:5443`；远程 Agent 需绑定 `0.0.0.0` |
| `Platform__AgentCertificatePath` / `Platform__AgentCertificatePassword` | 代理监听 TLS 证书；非 Development 必填，Development 缺省自动生成 |
| `Server__Agents__PublicUrl` / `Gateway__PluginAgents__PublicUrl` | 入网命令与面板使用的代理对外地址；需与代理监听一致，默认 `https://127.0.0.1:5443` |
| `Gateway__PluginAgents__SidecarImage` | `agent.mode=sidecar` 自动拉起的网关 Agent 镜像（可由 `docker build -f deploy/images/agent.Dockerfile .` 构建），默认 `cardo-agent:latest` |
| `Panel__PublicBaseUrl` | 面板对外纯 origin；OIDC 回调、WebAuthn origin、邀请与 Agent 下载地址都由它派生 |
| `Idp__Issuer` | IdP 对外纯 origin；OIDC issuer 的唯一来源，非 Development 必须 https |
| `Idp__InternalUrl` | 控制面服务端调用 IdP（含 OIDC 换码、introspection、JWKS 与内部 API）的地址；为空时回退 `Idp__Issuer` |
| `Idp__ListenAddress` | 置为 `0.0.0.0`，容器内的 APISIX 才能经 `cardo-host` 访问 IdP |
| `Idp__InternalApiToken` | IdP 内部 API 令牌；与 `Gateway__CardoAuth__ServiceToken` 必须同值 |
| `Panel__Oidc__ClientId` / `Panel__Oidc__ClientSecret` | 面板 OIDC 客户端；密钥至少 32 字符，初始化/启动时由控制面注册到 IdP，IdP 不再单独配置；该客户端标记为系统客户端，不能通过管理 API 修改或删除 |
| `Gateway__Apisix__AdminKey` | APISIX Admin API 密钥 |
| `Gateway__CardoAuth__Redis__{Host,Port,Password,HealthHost}` | cardo-auth 插件使用的 Redis 连接；HealthHost 是控制面健康检查地址（宿主运行且 Redis 在容器时填 `127.0.0.1`，留空复用 Host） |
| `Gateway__CardoAuth__ResolveUrl` | 令牌解析地址，必须是 APISIX 容器可达的地址（本地为 `http://cardo-host:5081/...`） |
| `Gateway__CardoAuth__ServiceToken` | 令牌解析服务令牌；与 `Idp__InternalApiToken` 同值 |
| `OBSERVE_INGEST_TOKEN` / `OBSERVE_M2M_TOKEN` | Cardo Observer 写入/查询令牌；由 `bootstrap` 生成，compose 与控制面共用 |
| `Gateway__LogPipeline__SinkUrl` / `Gateway__LogPipeline__Token` | APISIX 日志插件向 observe-gateway 投递的地址与令牌；默认 `http://observe-gateway:4318` |
| `Observability__LogStore__Url`、`Observability__LogStore__BearerToken` | 网关日志与实时观测查询地址与只读令牌；默认指向 `observe-gateway`（`http://127.0.0.1:4318`） |
| `Server__Telemetry__Store`、`Server__Telemetry__ReadStore`、`Server__Telemetry__Observer__*` | 服务器遥测读写模式（默认 `observer`，可选内置 `postgres` 内部表）及 `observe-gateway` 读写地址与令牌 |
| `Observability__RealtimeMap__GeoIp__Enabled` | 默认 `false`；开启时必须在 `Observability:RealtimeMap:DataDirectory` 准备 `GeoLite2-City.mmdb` / `ip2region.xdb`，否则控制面拒绝启动 |
| `ReverseProxy__Mode` | `none`（默认直连，不信任转发头）或 `trusted`；经反向代理部署时必须设为 `trusted`，否则审计 IP 失真、全站登录/MFA 限流退化为共享桶、内网来源判断不可靠 |
| `ReverseProxy__KnownProxies` / `ReverseProxy__KnownIPNetworks` | 可信代理 IP / CIDR 列表；`trusted` 时至少配置一个（本地反向代理也需显式配置） |
| `ReverseProxy__ForwardLimit` | 信任的转发跳数，默认 `1` |

首次部署的密钥与地址由上面的 `bootstrap` 一次生成（默认不覆盖已有文件）；生成后可执行自检：

```bash
dotnet run --project tools/Cardo.Cli -- doctor --file deploy/secrets/cardo.env --online
```

`doctor` 检查地址、连接串、令牌/口令一致性、`ReverseProxy:Mode` 与在线 discovery。初始化完成后，向导会展示一次本地恢复口令（break-glass），请立即保存；IdP 单实例部署，不支持多实例共享会话。

### 本机恢复与修复命令

以下命令在控制面主机执行，读取环境文件/环境变量（不要用命令行参数传递口令）：

```bash
# IdP 已初始化但控制面未初始化（匿名 /api/setup/complete 返回 409）时恢复控制面
dotnet run --project tools/Cardo.Cli -- admin recover-setup
# 用标准输入设置恢复口令（避免在终端回显）
dotnet run --project tools/Cardo.Cli -- admin recover-setup --stdin

# 面板 OIDC 客户端缺失、属性被改或密钥不一致，/health 报告 panel-client 未就绪时修复
dotnet run --project tools/Cardo.Cli -- admin repair-panel-client

# 本地恢复口令轮换 / 禁用 / 启用（rotate 默认生成并只显示一次，可用 --stdin 读取）
dotnet run --project tools/Cardo.Cli -- admin breakglass rotate
dotnet run --project tools/Cardo.Cli -- admin breakglass disable
dotnet run --project tools/Cardo.Cli -- admin breakglass enable
```

`repair-panel-client` 读取 `ConnectionStrings__Idp`、`Panel__Oidc__ClientId`、`Panel__Oidc__ClientSecret`、`Panel__PublicBaseUrl`，并在可能时通知运行中的 IdP 失效客户端缓存。IdP 正常时，平台管理员也可以在面板“平台设置”页强再认证后轮换或禁用本地恢复口令。

### 平台备份与恢复（`cardo backup`）

通过标准 `pg_dump` / `pg_restore`（本机或 `--pg-container` 容器内）备份与恢复控制库 `cardo`、身份库 `cardo_idp` 及可选的 Data Protection 密钥环，并生成带 SHA-256 清单的 `manifest.json`：

```bash
# 创建备份（若数据库运行在 cardo-postgres 容器内，可加 --pg-container cardo-postgres）
dotnet run --project tools/Cardo.Cli -- backup create --out backups/2026-12-18 --include-keys

# 校验备份完整性与 SHA-256
dotnet run --project tools/Cardo.Cli -- backup verify --dir backups/2026-12-18

# 恢复数据库与密钥环（先强制校验清单，需显式传入 --confirm）
dotnet run --project tools/Cardo.Cli -- backup restore --dir backups/2026-12-18 --confirm --restore-keys
```

Agent 的构建、入网与运行说明见 `agent/README.md`。网关代理与服务器代理统一使用 gRPC `AgentControl`（`Session` 控制流、`BulkSession` 数据流、`ReportTelemetry` 遥测、`RenewCertificate` 续期；服务器代理协商 `protocolVersion=4` 并发送应用层 `SessionHeartbeat`）。`/agent/v1` 仅保留一次性入网 `POST /agent/v1/enroll` 与 gRPC 命令执行期间的插件包下载 `GET /agent/v1/packages/{versionId}`。

### 健康检查、错误契约与能力化

- 统一错误响应：`{ "code", "message", "details?", "fieldErrors?", "traceId" }`；所有请求响应头返回 `X-Request-Id`，可通过 `Errors:LegacyEnvelope=true` 回退旧错误包络。BFF 下游错误映射默认开启，可用 `Bff:ErrorMapping:Enabled=false` 回退。
- 就绪检查：Host 暴露 `/health/live`、`/health/ready` 与兼容别名 `/health`（返回 `healthy / degraded / unhealthy` 及带 `code`、`remediation` 的检查项）；IdP 同样暴露 `/health/live`、`/health/ready`。Host 检查 PostgreSQL、配置自检、IdP、Cardo Observer（经 `observe-gateway /health/ready`，或启用时的内置 PostgreSQL 遥测）、Redis（AUTH+PING）与关键后台服务；面板顶部在依赖降级或健康请求失败时显示不可用/错误项。
- 能力化：`GET /api/gateway/instances/{id}/capabilities` 返回实例运行时、路径可写性、端口段、插件、证书、指标及操作决策，并附带 `observedAt`、`agentLastSeenAt`、`stale` 与 `manifestError`；运行时清单超限或解析失败时拒绝覆盖上一次有效清单，过期能力显式标注 `stale`，不可用操作显示原因码与修复建议。服务器能力随 `ServerResponse.agent.capabilities` 与结构化 `capabilityManifest`（含 `observedAt`、`revision`、原因码）返回。
- 只读约束：`read_only` 在控制面与代理双层生效；只读节点不参与应用部署，只读代理拒绝文件写入、容器变更、应用部署、自更新以及网关配置/插件写操作并返回 `read_only`，只读查询与文件读取不受影响。容器日志单次超过 1MiB 时以 `truncated` 错误帧结束并在接口响应中标记。
- 观测与告警语义：遥测批次在目标持久化成功后才确认序号，失败返回 `retry`；超出服务端时间窗口的样本丢弃并计入 `cardo_server_telemetry_dropped_total{reason="clock_skew"}`。审计事件统一携带 `request_id`（`cardo.trace_id`），网关日志游标按 `(occurredAt, id)` 稳定翻页；指标与告警只汇总成功抓取，无数据或抓取失败不会自动解除已有告警，通知失败会在后续评估中重试。
- 默认值：`GET /api/servers/defaults` 提供服务端表单默认值；网关新建向导默认 `managed`、两步收集基本信息与实例端点，可稍后由代理登记。
- 服务器遥测默认按服务端下发的 15 秒采集/上报策略运行；详情页切换到「1s 实时」时下发 1 秒采样查看租约（`Server:Telemetry:WatchReportIntervalMs` 默认 `1000`），并经 SSE `GET /api/servers/{id}/telemetry/live/stream` 推送增量样本，租约结束后自动恢复默认频率。在线状态由协议 v4 `SessionHeartbeat` 驱动，与遥测写入解耦。

### Cardo Observer 轻量观测底座

主仓库内置完整的 **Cardo Observer** 轻量底层观测体系（`VictoriaMetrics + VictoriaLogs + VictoriaTraces + vmalert + observe-gateway`），通过 `deploy/compose/observer.yaml` 接入 `cardo` 网络，直接服务于现有 `Cardo.Host` 与管理面板（不部署独立第三方 UI 进程，稳态总内存约 250–400 MiB，硬上限 ~704 MiB）：

#### 1. 读写隔离、存储引擎与实时性
- **读写分离与安全边界**：外部写入统一走 `/ingest/*` 与 `/v1/*`（`OBSERVE_INGEST_TOKEN`），控制面查询与 `vmalert` 走 `/query/*`（`OBSERVE_M2M_TOKEN`）；浏览器仅访问 `Cardo.Host`，不直连底层存储端口。
- **低时延参数**：VictoriaMetrics 已启用 `-search.latencyOffset=5s`、`-search.maxQueryDuration=15s`（新写入或抓取指标 5 秒内可查，默认保留 `30d`）；VictoriaLogs 通过 `observe-gateway` 启用 `FlushInterval = -1` 零缓冲流式转发 `/select/logsql/tail`（默认保留 `30d`）；VictoriaTraces 保留 `14d`；`vmalert` 每 `30s` 评估一次 [rules.yaml](deploy/observer/alerts/rules.yaml) 规则，并通过 Webhook（`/api/internal/alerts/vmalert`）向 `Cardo.Host` 推送告警事件。

| 容器服务 | 镜像 / 构建源 | 内存上限 / 缓存上限 | 默认回环端口 |
|---|---|---|---|
| `victoriametrics` | `victoriametrics/victoria-metrics:v1.132.0` | `192m` / `128MiB` | `127.0.0.1:18428` |
| `victorialogs` | `victoriametrics/victoria-logs:v1.43.1` | `192m` / `128MiB` | `127.0.0.1:19428` |
| `victoriatraces` | `victoriametrics/victoria-traces:v0.5.0` | `192m` / `128MiB` | `127.0.0.1:10428`, `:4317` |
| `vmalert` | `victoriametrics/vmalert:v1.132.0` | `64m` / — | 内部 `:8880` |
| `observe-gateway` | `deploy/images/observe-gateway.Dockerfile` | `64m` / — | `127.0.0.1:4318` |
| `ebpf-flow`（可选） | `grafana/beyla:2.1.0`（仅 Linux 内核 ≥ 5.8） | `256m` / — | `network_mode: host` → `:4318` |

#### 2. 启动、停止与模拟数据回填
默认本地主编排通过 `-f deploy/compose/observer.yaml` 启用（共享 `cardo` 网络，APISIX `cardo-auth-logger` 直接向 `http://observe-gateway:4318` 投递）：

```bash
# 校验编排配置（只读）
docker compose -f deploy/compose/observer.yaml -f deploy/compose/ebpf-flow.yaml config -q

# 启动 5 容器轻量观测底座
docker compose --env-file deploy/secrets/cardo.env -f deploy/compose/observer.yaml up -d --build

# 可选（Linux 节点）：启用 eBPF 全流量旁路采集（L4/L7/长连接实时带宽，排除随机源端口防高基数）
docker compose --env-file deploy/secrets/cardo.env -f deploy/compose/ebpf-flow.yaml up -d

# 停止底座（保留数据卷）
docker compose -f deploy/compose/observer.yaml down

# 可选：发送 60 分钟历史回填并持续推送实时模拟数据（含 eBPF L4/L7 流量时序，用于跨平台验收）
cd observer && go run ./cmd/sample-gen -target http://127.0.0.1:4318 -vm http://127.0.0.1:18428 -window 60m -step 30s -live
```

#### 3. 面板功能与控制面适配器映射

面板观测入口独立为「观测」模块（`/observe/*`）：`/observe/gateways`（网关指标）、`/observe/network`（网络流量）、`/observe/realtime`（实时地图）、`/observe/logs`（日志）、`/observe/traces`（链路）、`/observe/alerts`（统一告警）。旧路径（如 `/audit/live`）保留带查询参数的重定向。所有观测页采用双轨数据：15 秒持久化冷路径（VictoriaMetrics/Logs/Traces）用于历史区间，按需开启的 1 秒 SSE 热路径用于实时观察；刷新为增量合并（`keepPreviousData` + ECharts 增量 `setOption` + SSE 环形缓冲），不整页重载。

- **网关日志与网关审计**：`ObserverGatewayLogStore` 经 `observe-gateway /query/logs/*` 访问 VictoriaLogs，游标按 `(occurredAt, id)` 稳定分页，缺失时间戳或非法 JSON 行跳过并向调用方返回 warning；`RealtimeTrafficStore.Observer` 并行执行 3 条 `stats_query` 为实时大屏提供 1 秒聚合帧。APISIX `cardo-auth-logger` 直接向 `/ingest/gateway/{logs,stream}` 投递。
- **网关指标（按实例/路由）**：`GatewayMetricCollector` 默认每 `15s`（最小 `5s`，`Observability:GatewayMetrics:IntervalSeconds`）按实例抓取 APISIX `/apisix/prometheus/metrics`，由 `GatewayMetricObserverWriter` 写入 `observe-gateway /ingest/gateway/metrics`（`cardo_gw_http_requests_total`、`cardo_gw_http_latency_bucket`、`cardo_gw_bandwidth_bytes_total`、`cardo_gw_connections`、`cardo_gw_auth_requests_total`，带 `deployment_id/instance_id/route/service` 标签，单次最多 200 个路由-服务组合）；PG 汇总表继续服务平台告警。`GatewayMetricsQueryService` 提供 `GET /api/observability/gateways/{id}/metrics`（QPS、状态码分布、P50/P95/P99、带宽、连接数、Top 路由，VM 不可用时回退 PG 并标记 `vmAvailable: false`）；`GatewayLiveWatchHub` 提供 `GET /api/observability/gateways/{id}/live` 1 秒 SSE 直抓（每部署最多 20 个查看者，不写库）。
- **全量网络流量（eBPF + PromQL）**：`deploy/observer/ebpf/beyla.yaml` 仅针对 Cardo 业务端口（`5080,5081,9080,9280,9088,8080` 及内置 APISIX 端口 `19080,19180,19091,19100,19443`）启用发现（严禁在开发机/共享宿主使用 `open_ports: "1-65535"`，避免 `pid: host` 下扫描无关进程 ELF 二进制导致持续读盘），并通过 OTLP/HTTP 将 `beyla_network_flow_bytes_total`（10s 周期刷出，覆盖 L4/L7 与进行中长连接）和 L7 RED 指标写入 VictoriaMetrics；`NetworkTrafficQueryService` 与 `NetworkTrafficEndpoints`（`/api/observability/traffic/{status,overview,series,flows}`）提供按连接流、端口、协议、来源 IP 与 L7 服务的实时带宽与趋势聚合，并在 `RealtimeTrafficHub` 大屏摘要中补充入/出站实时带宽。Beyla 启用 `attributes.instance_id.dns` 以便按主机归因。流量接口支持 `serverId`、`iface` 与 `source=auto|ebpf|agent` 过滤，`GET /api/observability/traffic/scopes` 返回可选作用域；Windows / macOS、未启动 eBPF 容器或按网卡查询时自动回落到 Agent 上报的 `cardo_server_net_iface_{rx,tx}_bytes_total{server_id,iface}`，图表标注数据来源。实时地图 SSE 支持 `gatewayId` 过滤（内存过滤，不增加 VictoriaLogs 查询）。
- **服务器遥测**：默认 `Server:Telemetry:Store=observer` 与 `ReadStore=observer`，`ServerMetricObserverStore` 批量写入 `observe-gateway`（含每网卡计数器，按名称排序、单节点最多 32 块），`ObserverServerMetricReader` 按 PromQL 查询并还原真实网卡、磁盘与磁盘 IO；`GET /api/servers/{id}/telemetry/interfaces` 返回逐网卡速率与汇总（VM 不可用时回退内存实时缓冲）；`postgres` 仅作为平台内置表存储选项。批次在持久化成功后才向 Agent 确认序号，失败返回 `retry`；超窗样本丢弃并计入 `cardo_server_telemetry_dropped_total{reason="clock_skew"}`；控制面保留 10 分钟 1 秒内存实时缓冲。
- **日志与链路（`/observe/logs`、`/observe/traces`）**：`ObserverStreamEndpoints` 提供 `/api/observability/logs/{query,tail}`（SSE 零缓冲转发，结构化过滤由 `ObserverStreamQueryBuilder` 生成受控 LogsQL）、`GET /api/observability/logs/histogram`（按时间分桶的日志量直方图）、`/api/observability/traces`（支持 `operation`、`minDurationMs`、`errorOnly`）与 `GET /api/observability/traces/{traceId}`（8–64 位十六进制直查）；面板提供 500 条环形缓冲（后台页签自动暂停）、Span 父子缩进瀑布图与 Span 详情；上游错误显式展示。
- **统一告警（`/observe/alerts`）**：`vmalert` Webhook 推送的 firing/resolved 事件以 `vmalert:*` 类型持久化到平台告警事件表，与平台内置评估告警统一查询（`source=all|platform|vmalert`）；节点指标规则在同页第二个页签维护。
- **平台告警与网关健康**：网关指标与告警只汇总成功抓取，窗口内无成功抓取或抓取失败会产生 `gateway_scrape_failed`；无数据或不可用键不会自动解除已有告警，通知失败会在后续评估与恢复事件中重试。网关健康同时探测数据面端口与 Admin 插件可读性，失败或超时标记为 `unknown` 并记录健康变更时间。

#### 4. `observe-gateway (:4318)` 端点参考

| 方向 | 端点 | 用途 | 后端映射 |
|---|---|---|---|
| 写入 | `POST /v1/metrics` / `/v1/logs` / `/v1/traces` | OTLP/HTTP 全信号接入 | VM / VL / VT |
| 写入 | `POST /ingest/gateway/logs` | 网关访问与鉴权审计日志（JSON / NDJSON） | VictoriaLogs `/insert/jsonline` |
| 写入 | `POST /ingest/gateway/stream` | 网关实时访问流（JSON / NDJSON） | VictoriaLogs `/insert/jsonline` |
| 写入 | `POST /ingest/containers/logs` | 主机与容器日志（JSON / NDJSON） | VictoriaLogs `/insert/jsonline` |
| 写入 | `POST /ingest/servers/metrics` | 服务器遥测样本（转 `cardo_server_*`，含逐网卡 `cardo_server_net_iface_*`） | VictoriaMetrics `/api/v1/import/prometheus` |
| 写入 | `POST /ingest/gateway/metrics` | 网关按实例/路由指标快照（转 `cardo_gw_*`） | VictoriaMetrics `/api/v1/import/prometheus` |
| 写入 | `POST /api/v1/write` | Remote Write 协议透传 | VictoriaMetrics `/api/v1/write` |
| 查询 | `GET/POST /query/metrics/*` | PromQL 即时/范围查询 | VictoriaMetrics |
| 查询 | `GET/POST /query/logs/*` | LogsQL 查询、`stats_query` 与 `/tail` 实时流 | VictoriaLogs |
| 查询 | `GET /query/traces/*` | Jaeger Query API（`/api/services`、`/api/traces`） | VictoriaTraces `/select/jaeger/*` |
| 探针 | `GET /health/live` / `GET /health/ready` | 网关存活与下游存储就绪探测 | VM / VL / VT / vmalert |

### 依赖与镜像

- 依赖固定 `Microsoft.Bcl.Cryptography 10.0.16` 以修复已知漏洞；发布前执行依赖漏洞扫描。
- `Cardo.Host` 与 `Cardo.IdpHost` 作为平台底座由部署编排或本机进程管理，不属于应用商店内置应用；镜像可由仓库根目录构建：
  - 控制面：`docker build -f deploy/images/host.Dockerfile .`（多阶段构建，包含面板前端，默认暴露 `5080` 与 `5443`，需提供 `ConnectionStrings__Default`、`Panel__*`、`Idp__*`、`Platform__AgentCertificatePath`、`DataProtection__CertificatePath` 等非 Development 配置）。
  - 身份服务：`docker build -f deploy/images/idp.Dockerfile .`（多阶段构建，包含门户前端；镜像已设置 `Idp__ListenAddress=0.0.0.0`，运行容器需提供 `ConnectionStrings__Idp`、`Idp__Issuer`、`Idp__InternalApiToken`、`DataProtection__CertificatePath/Password` 等非 Development 配置）。

## 开发约定

- 提交前至少通过上述构建与检查命令；本项目不使用自动化测试，验收以本机可运行环境为准。
- 不提交构建产物、运行数据、密钥与本机配置；忽略规则见 `.gitignore`。
- 内部设计、过程与运维文档不随仓库分发。
- 提交信息按阶段或主题聚合，一次提交对应一个完整可用的改动。
