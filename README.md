# Cardo

Cardo is an infrastructure management platform built around a node pool and an
app store. The control plane, Cardo IdP and the APISIX data plane run as
independent processes.

Cardo 是基础设施纳管平台：以节点池与应用商店纳管服务器、容器与第一方应用；控制面、身份服务与网关数据面独立运行。

## 仓库结构

| 路径 | 内容 |
|---|---|
| `src/` | .NET 控制面与身份服务：`Cardo.Host`（控制面/面板 BFF/Agent 接入）、`Cardo.IdpHost`（OIDC 身份服务）、`Cardo.Identity`、`Cardo.Platform`、`Cardo.ServerControl`、`Cardo.Apps`、`Cardo.GatewayControl`、`Cardo.Certificates`、`Cardo.Observability`、`Cardo.Data`、`Cardo.Shared` |
| `agent/` | 节点与网关 Agent（Go） |
| `web/` | 面板与门户前端（React + TypeScript + Vite） |
| `proto/` | Agent gRPC 协议定义 |
| `deploy/` | 本地与部署编排：compose、APISIX、ClickHouse、HAProxy、Prometheus、k6 与镜像构建文件 |
| `samples/` | 示例上游、插件与应用包 |
| `tools/` | 跨平台工具项目：CLI、数据库迁移、插件打包、种子数据 |
| `AGENTS.md` | 项目开发契约（强制） |

## 环境要求

- .NET SDK 10.0.402（见 `global.json`，允许 `latestFeature` 前滚）
- Go 1.25+
- Node.js 20.19+ 或 22.12+，npm 10+
- Podman 或 Docker（含 compose）用于本地依赖服务

## 构建

```bash
# .NET 控制面与工具
dotnet build Cardo.slnx --disable-build-servers

# 节点 Agent
cd agent && go build ./...

# 面板与门户
cd web && npm ci && npm run build
```

前端开发服务器：`npm run dev:panel`、`npm run dev:portal`。

## 本地运行

依赖服务定义在 `deploy/compose/`，口令与密钥放在本机 `deploy/secrets/dev.env`（该目录已被 `.gitignore` 忽略，不提交）。先准备文件并加载：

```bash
export CARDO_DB_PASSWORD='<postgres 口令>'
export CARDO_REDIS_PASSWORD='<redis 口令>'
export CARDO_CLICKHOUSE_PASSWORD='<clickhouse 口令>'
export CARDO_ADMIN_KEY='<APISIX admin key>'
export CARDO_VIEWER_KEY='<APISIX viewer key>'
export CARDO_ADMIN_KEY_B='<B 网关 admin key>'
export CARDO_VIEWER_KEY_B='<B 网关 viewer key>'
export CARDO_ETCD_ROOT_PASSWORD='<etcd root 口令>'
export CARDO_IDP_INTERNAL_TOKEN='<IdP 内部令牌>'
export CARDO_PANEL_CLIENT_SECRET='<OIDC 客户端密钥>'

docker compose --env-file deploy/secrets/dev.env \
  -f deploy/compose/postgres.yaml \
  -f deploy/compose/redis.yaml \
  -f deploy/compose/mailpit.yaml \
  -f deploy/compose/clickhouse.yaml \
  -f deploy/compose/apisix.yaml \
  -f deploy/compose/apisix-b.yaml up -d --build
```

- Postgres 首次初始化会创建 `cardo` 与 `cardo_idp`；已有数据卷时需手工执行 `CREATE DATABASE cardo_idp OWNER cardo`。
- `etcd-auth` 由 `deploy/images/etcd-auth.Dockerfile` 本地构建：官方 etcd 镜像不含 shell，无法串联初始化命令。
- ClickHouse 绑定 `127.0.0.1:18123`；APISIX 在 `cardo` 网络内以 `clickhouse:8123` 写入网关日志。
- Mailpit 提供本地 SMTP（`127.0.0.1:1025`）与收件箱（`http://localhost:8025`）。
- `apisix.yaml` / `apisix-b.yaml` 是**演示实例**：配置以只读方式挂载，内置 `cardo-auth` 与 `cardo-auth-logger`，但**不支持**面板下发插件包或改写四层监听。需要这些能力时使用可管理实例编排（见 `docs/目标架构方案.md` 的 `gateway-managed` 剖面）。

网关端口（仅绑定回环）：

| 端口 | 用途 |
|---|---|
| `9080` / `9081` | HTTP 数据面（A / B） |
| `9443` / `9444` | HTTPS 数据面（A / B） |
| `9180` / `9181` | Admin API（A / B；B 容器内为 9180） |
| `9091` / `9191` | Prometheus 指标（A / B；B 容器内为 9091） |
| `9100` / `9101` | 四层监听示例（A / B） |
| `9090` / `9092` | APISIX Control API，仅容器内 `127.0.0.1`，不发布 |

启动服务（`ASPNETCORE_ENVIRONMENT=Development` 时密钥环与非开发证书要求放宽）：

```bash
set -a; . deploy/secrets/dev.env; set +a
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Cardo.Host    # http://localhost:5080
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Cardo.IdpHost # http://localhost:5081
```

面板从 `web/dist/panel` 托管，启动前先完成上面的前端构建。首次访问 `http://localhost:5080` 进入初始化向导，创建管理员并配置 SMTP（本地填 `127.0.0.1:1025`，无认证、无 TLS）。

应用侧环境变量（Windows 用 `$env:NAME="value"` 逐个设置）：

| 变量 | 说明 |
|---|---|
| `ConnectionStrings__Default` / `ConnectionStrings__Idp` | 控制库与身份库连接串，含口令 |
| `DataProtection__KeysPath` | 可持久化密钥环目录，默认落在用户本地数据目录 |
| `Panel__PublicBaseUrl` | 面板对外纯 origin；OIDC 回调、WebAuthn origin、邀请与 Agent 下载地址都由它派生 |
| `Idp__Issuer` | IdP 对外纯 origin；OIDC issuer 的唯一来源，非 Development 必须 https |
| `Idp__InternalUrl` | 控制面调用 IdP 内部 API 的地址；为空时回退 `Idp__Issuer` |
| `Idp__ListenAddress` | 置为 `0.0.0.0`，容器内的 APISIX 才能经 `cardo-host` 访问 IdP |
| `Idp__InternalApiToken` | IdP 内部 API 令牌；与 `Gateway__CardoAuth__ServiceToken` 必须同值 |
| `Panel__Oidc__ClientId` / `Panel__Oidc__ClientSecret` | 面板 OIDC 客户端；密钥至少 16 字符，初始化/启动时由控制面注册到 IdP，IdP 不再单独配置 |
| `Gateway__Apisix__AdminKey` | APISIX Admin API 密钥 |
| `Gateway__CardoAuth__Redis__{Host,Port,Password}` | cardo-auth 插件使用的 Redis 连接 |
| `Gateway__CardoAuth__ResolveUrl` | 令牌解析地址，必须是 APISIX 容器可达的地址（本地为 `http://cardo-host:5081/...`） |
| `Gateway__CardoAuth__ServiceToken` | 令牌解析服务令牌；与 `Idp__InternalApiToken` 同值 |
| `Gateway__LogPipeline__Password`、`Observability__LogStore__Password`、`Server__Telemetry__ClickHouse__Password` | ClickHouse 口令 |
| `Observability__RealtimeMap__GeoIp__Enabled` | 默认 `false`；开启时必须在 `Observability:RealtimeMap:DataDirectory` 准备 `GeoLite2-City.mmdb` / `ip2region.xdb`，否则控制面拒绝启动 |

首次部署可用内置工具生成一套一致的密钥与地址：

```bash
dotnet run --project tools/Cardo.Cli -- bootstrap --out deploy/secrets
set -a; . deploy/secrets/cardo.env; set +a
dotnet run --project tools/Cardo.Cli -- doctor --file deploy/secrets/cardo.env --online
```

`bootstrap` 默认不覆盖已有文件；`doctor` 检查地址、令牌一致性与在线 discovery。初始化完成后，向导会展示一次本地恢复口令（break-glass），请立即保存。

> 升级注意：面板 OIDC 客户端现在由控制面注册到 IdP，IdP 不再读取 `Idp:Panel:*`。如果旧部署的 `Panel__Oidc__ClientSecret` 与 IdP 中已存的客户端密钥不一致，启动后 `/health` 会报告 `panel-client` 未就绪；先用 break-glass 登录并轮换密钥，或在 IdP 管理界面重置该客户端密钥。

Agent 的构建、入网与运行说明见 `agent/README.md`。

## 开发约定

- 提交前至少通过上述三条构建命令；本项目不使用自动化测试，验收以本机可运行环境为准。
- 不提交构建产物、运行数据、密钥与本机配置；忽略规则见 `.gitignore`。
- 内部设计、过程与运维文档不随仓库分发。
- 提交信息按阶段或主题聚合，一次提交对应一个完整可用的改动。
