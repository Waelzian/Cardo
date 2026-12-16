# 项目开发契约

本文件是本项目的强制约束，优先于默认行为。所有参与本项目的 Agent 和开发者都必须遵守。

Cardo 是基础设施纳管平台：以节点池与应用商店纳管服务器、容器与第一方应用，控制面、身份服务与 APISIX 数据面独立运行。

## 1. 先找现成方案

遇到问题或需要实现功能时，先在 GitHub 检索同类型的成熟开源项目，评估许可证、维护状态、活跃度，以及与 .NET 10、PostgreSQL、Redis、APISIX 的集成成本，优先复用而不是自己造。

不要自行编写试验性脚本去"验证可行性"。确实找不到合适项目，或评估后无法判断时，立即停止并说明情况，不要猜测着往下推。

## 2. 方案先确认

任何功能在动手前必须先给出方案，包含：功能范围、接口与数据结构、界面形态、依赖项、跨平台影响、验收方式。得到确认后才开始实现。

方案在执行中发生变化时，同样需要重新确认，不得自行扩大或缩小范围。

## 3. 业务优先

除非特别说明，优先交付可用的业务功能，而不是为极低概率发生的安全问题编写大量契约测试或防御性代码。

安全底线仍按标准做法实现：密码哈希、令牌签名与校验、参数化查询、输出编码、密钥不落日志。这些属于正常实现，不算额外防御。

## 4. 完整交付

方案确认后必须交付完整功能，不降级、不留占位、不写 TODO 桩、不做"后续再补"。

确实无法完成时，必须在开始前说明原因和替代方案；不得做到一半静默缩水。

## 5. 仓库结构

- 源码在 `src/`，节点与网关 Agent 在 `agent/`，前端在 `web/`，协议在 `proto/`，部署配置在 `deploy/`，示例在 `samples/`，跨平台工具在 `tools/`。
- `README.md` 是仓库构建、运行与目录结构的唯一入口；修改结构或构建方式时同步更新。
- 不提交本机路径、机器名、盘符、密钥、运行数据、日志、构建产物或编辑器缓存。
- 文本文件使用 UTF-8 与 LF 换行（见 `.gitattributes`、`.editorconfig`）。
- 每份文档只有一处权威版本，不产生"v2""最终版""副本"这类文件；内容迭代直接改原文件。
- 内部设计与过程文档不随仓库分发；仓库内只保留协作与运行所需内容。

## 6. 不做测试

本项目不编写单元测试、集成测试、契约测试，也不搭建测试框架。

替代方式是：每个阶段交付可由项目负责人实际操作验收的运行环境；构建与启动说明写入 `README.md`。

## 7. 本地与跨平台环境

- **Docker 硬性约束**：未经项目负责人明确许可，不得启动 Docker（包括守护进程、容器、`docker compose` 服务与镜像构建）或 Podman；只读检查（`docker ps`、`docker inspect`、`docker compose config`）不受限。经许可使用后必须立即停止所有容器与 compose 服务，并按本机平台关闭 Docker 服务/守护进程，确认无残留容器、进程或端口监听；不得让 Docker 在后台常驻或开机自启，不得长期占用 CPU、内存、磁盘与端口。不得以“验收”“调试”“构建”为由默认启动 Docker。
- 应用直接运行；依赖服务（PostgreSQL、Redis、Mailpit、etcd、APISIX、示例上游）通过 `deploy/compose` 下的容器编排启动，支持 Podman 或 Docker。
- 代码、配置与构建流程必须能在 Windows、Linux、macOS 上工作；文件路径使用相对路径与跨平台 API，不硬编码盘符、用户目录或主机名。
- 平台特定的开发脚本不随仓库分发；仓库内只保留跨平台命令与工具，且不得要求开发者安装仅存在于某一平台的运行时。
- 本地密钥与环境变量由开发者自行准备，不提交到仓库。

## 8. 代码组织与分层

- **一个文件一个主题**。端点、服务、存储、契约分开成文件；单文件超过约 300 行必须拆分。"God service"、把所有接口塞进一个 `*Endpoints.cs`、把所有 DTO 塞进一个 `*Contracts.cs` 都属于违规。
- **命名空间即分层**，一律按 `Cardo.<模块>.<层>` 命名，常用层目录：
  - `Endpoints/`：只做参数校验、调用服务、组装响应，不写业务规则、不直接访问数据库。
  - `Services/`：业务规则与流程编排。
  - `Stores/`：数据访问，按现有分层约定使用 EF Core 或 Dapper。
  - `Security/`：哈希、令牌、加密、WebAuthn 等协议与密码学实现。
  - `Contracts/`：请求与响应记录，按领域拆分文件（`AuthContracts.cs`、`UserContracts.cs`…）。
  - `Entities/`：持久化实体。
  - `Infrastructure/`：宿主装配、中间件、校验辅助。
- **模块依赖单向**：
  - IdP 栈：`Cardo.IdpHost → Cardo.Identity → Cardo.Platform → Cardo.Data → Cardo.Shared`；IdP 只读写 `IdpDbContext`，不引用 `ControlPanel`、`ServerControl`、`Apps`、`GatewayControl`，不直读控制面库。
  - 控制面栈：`Cardo.Host → Cardo.Apps / Cardo.ControlPanel / Cardo.ServerControl / Cardo.GatewayControl / Cardo.Certificates / Cardo.Identity / Cardo.Observability → Cardo.Platform → Cardo.Data → Cardo.Shared`；控制面只读写 `CardoDbContext`，不直读身份库。
  - `Cardo.ControlPanel` 不引用 `Cardo.Identity`；身份概览、资源目录与身份管理经 Host 的 `PanelAuth` 调 IdP API。
  - `Cardo.GatewayControl` 通过 `Cardo.Certificates` 的证书接口完成 TLS 绑定；`Cardo.Certificates` 不引用任何业务模块。
  - `Cardo.Platform`、`Cardo.Data` 不引用业务模块；跨模块协作走服务接口，不直接读对方 schema。
- 数据面与身份服务是独立进程：APISIX 不嵌入 Host；`cardo-auth` 只读 Redis、调 IdP 内部 resolve，不依赖 Control Plane。
- 新增目录或分层时，同步更新 `README.md` 的仓库结构说明。

## 9. 前端设计

- 面板与门户分离：面板在 `web/src/panel/{pages,api,hooks,components}/`，门户在 `web/src/portal/{pages,api,hooks,components}/`，跨端复用放 `web/src/shared/`；入口 HTML/TSX 在 `web/panel/` 与 `web/portal/`。
- 单个页面文件不超过约 250 行，复杂表单拆子组件。
- 视觉或交互改版前，先向项目负责人确认方向与范围，再开始实现；保持现有设计系统、可访问性与响应式基线，不凭默认审美直接重写页面。
- 前端构建必须跨平台，不依赖本机专属工具或脚本。

## 10. 提交节奏

- 不为单个小修复单独提交。同一主题的多处改动完成并自测通过后，统一提交一次。
- 提交信息按阶段或主题聚合，一次提交对应一个完整可用的改动。
- 未经明确要求不推送到远程仓库。
