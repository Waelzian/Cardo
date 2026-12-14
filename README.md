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

依赖服务定义在 `deploy/compose/`。运行前通过环境变量提供本机口令，不要写入仓库：

```bash
export CARDO_DB_PASSWORD='<postgres 口令>'
export CARDO_REDIS_PASSWORD='<redis 口令>'
export CARDO_ADMIN_KEY='<APISIX admin key>'
export CARDO_VIEWER_KEY='<APISIX viewer key>'
export CARDO_ETCD_ROOT_PASSWORD='<etcd root 口令>'

podman compose -f deploy/compose/postgres.yaml -f deploy/compose/redis.yaml up -d
podman compose -f deploy/compose/apisix.yaml up -d
```

启动服务：

```bash
dotnet run --project src/Cardo.IdpHost   # http://localhost:5081
dotnet run --project src/Cardo.Host      # http://localhost:5080
```

连接串、监听地址与密钥位置见 `src/Cardo.Host/appsettings.json`、`src/Cardo.IdpHost/appsettings.json`；敏感值通过环境变量或 .NET user-secrets 提供。Agent 的构建、入网与运行说明见 `agent/README.md`。

## 开发约定

- 提交前至少通过上述三条构建命令；本项目不使用自动化测试，验收以本机可运行环境为准。
- 不提交构建产物、运行数据、密钥与本机配置；忽略规则见 `.gitignore`。
- 内部设计、过程与运维文档不随仓库分发。
- 提交信息按阶段或主题聚合，一次提交对应一个完整可用的改动。
