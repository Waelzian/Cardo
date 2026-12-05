# 项目开发契约

本文件是本项目的强制约束，优先于默认行为。所有参与本项目的 Agent 和开发者都必须遵守。

> 2026-12-04 重新定位：Cardo 是**基础设施纳管平台**（Node + App Store），目标架构以 `docs/平台架构.md` 与 `docs/adr/0045-infrastructure-platform-and-three-plane-architecture.md` 为准。旧的“控制面板 = IdP/网关/服务器三模块”、`ControlPanel` 编排层与“黑白铰链”视觉描述在重构完成前只用于理解现有代码；`IdentityEdge`/`forward-auth` 热路径已于 Phase 2 删除。新代码按目标架构分层，新增目录/分层在 `docs/平台架构.md` 登记。重构期间新旧分层并存：现有代码按第 8 节，新增代码按 `docs/平台架构.md` 第 4 节，不要混用命名。
>
> 2026-12-04 文档收口：重构前的《控制面板-方案》、M3 历史审计与 `archive/` 归档已删除；原文见 git 历史。现行文档索引见 `docs/README.md`。旧阶段、旧模块名（Gateway/Management）、YARP 数据面与旧 UI 规则仅适用于已迁至 `D:\tmp\mc609-legacy-2026-11-21` 的历史代码。

## 1. 先找现成方案

遇到问题或需要实现功能时，先在 GitHub 检索同类型的成熟开源项目，评估许可证、活跃度，以及与 .NET 10、APISIX、PostgreSQL 的集成成本，优先复用而不是自己造。

不要自行编写试验性脚本去"验证可行性"。确实找不到合适项目，或评估后无法判断时，立即停止并说明情况，不要猜测着往下推。

## 2. 方案先确认

任何功能在动手前必须先给出方案，包含：功能范围、接口与数据结构、界面形态、依赖项、验收方式。得到确认后才开始实现。

方案在执行中发生变化时，同样需要重新确认，不得自行扩大或缩小范围。

## 3. 业务优先

除非特别说明，优先交付可用的业务功能，而不是为极低概率发生的安全问题编写大量契约测试或防御性代码。

安全底线仍按标准做法实现：密码哈希、令牌签名与校验、参数化查询、输出编码、密钥不落日志。这些属于正常实现，不算额外防御。

## 4. 完整交付

方案确认后必须交付完整功能，不降级、不留占位、不写 TODO 桩、不做"后续再补"。

确实无法完成时，必须在开始前说明原因和替代方案；不得做到一半静默缩水。

## 5. 目录与文档管理

- 源码在 `src/`，设计文档在 `docs/`，部署配置在 `deploy/`，运维脚本在 `tools/`，示例应用在 `samples/`。
- 每份文档只有一处权威版本，不产生"v2""最终版""副本"这类文件；内容迭代直接改原文件。
- 不提交临时文件、日志、构建产物、编辑器缓存；每个阶段结束前清理一次。
- 新增目录或移动文件时，同步更新 `docs/README.md` 索引。

## 6. 不做测试

本项目不编写单元测试、集成测试、契约测试，也不搭建测试框架。

替代方式是：每个阶段交付一个本机可运行的模拟环境，由项目负责人实际操作验收。

## 7. 本地环境

- 应用在本机直接运行，便于调试和观察。
- 依赖服务（PostgreSQL、Mailpit、etcd、APISIX、示例上游）用 Podman 容器运行，由 `deploy/compose` 下的编排文件统一管理。
- 每个阶段结束时必须能用一条命令起环境，并附一份演示步骤说明。

## 8. 代码组织与分层

- **一个文件一个主题**。端点、服务、存储、契约分开成文件；单文件超过约 300 行必须拆分。"God service"、把所有接口塞进一个 `*Endpoints.cs`、把所有 DTO 塞进一个 `Contracts.cs` 都属于违规。
- **命名空间即分层**，一律按 `Cardo.<模块>.<层>` 命名，常用层目录：
  - `Endpoints/`：只做参数校验、调用服务、组装响应，不写业务规则、不直接访问数据库。
  - `Services/`：业务规则与流程编排。
  - `Stores/`：数据访问，EF 或 Dapper 按《数据访问约定.md》归属。
  - `Security/`：哈希、令牌、加密、WebAuthn 等协议与密码学实现。
  - `Contracts/`：请求与响应记录，按领域拆分文件（`AuthContracts.cs`、`UserContracts.cs`…）。
  - `Entities/`：持久化实体。
  - `Infrastructure/`：宿主装配、中间件、校验辅助。
- **模块依赖单向（重构期）**：
  - `Cardo.IdpHost → Cardo.Identity → Cardo.Platform → Cardo.Data → Cardo.Shared`；IdP 只读写 `IdpDbContext`（`cardo_idp`），不引用 Control Panel、Gateway、Nodes、Apps，不直读控制面库。
  - `Cardo.Host → ControlPanel / GatewayControl / ServerControl / Certificates + PanelAuth → Cardo.Platform → Cardo.Data → Cardo.Shared`；控制面只读写 `CardoDbContext`（`cardo`），不直读身份库。
  - `Cardo.GatewayControl → Cardo.Certificates`：证书中心定义 `ICertificateTarget`/`ICertificateQuery`，网关实现 TLS 绑定与 APISIX 推送；`Cardo.Certificates` 不引用任何业务模块。
  - `Cardo.ControlPanel` 不再引用 `Cardo.Identity`；身份概览、资源目录、身份管理均通过 Host 的 `PanelAuth` 调 IdP 内部/用户 API。
  - `Cardo.IdentityEdge` 已于 Phase 2（2026-12-04）删除；网关 bearer 热路径由 APISIX `cardo-auth` + Redis 映射 + IdP `/api/internal/tokens/resolve` 承担。
  - Phase 1b 起 `web/` 拆为 panel 与 portal 两个入口：面板只调用 Control Plane/BFF；门户只调用 IdP origin，账户页不再留在面板。面板 Step-up 经 BFF 使用首方面板令牌（`cardo.panel`），通行密钥只在 IdP origin 使用。
  - `Cardo.Platform`、`Cardo.Data` 不引用业务模块；跨模块协作走服务接口，不直接读对方 schema。
  - 完整目标见 `docs/平台架构.md` 第 4 节与[重构-Phase1-后端契约](docs/重构-Phase1-后端契约.md)、[重构-Phase1b-前端契约](docs/重构-Phase1b-前端契约.md)、[重构-Phase2-网关令牌热路径契约](docs/重构-Phase2-网关令牌热路径契约.md)；新增代码不得复用旧 `ControlPanel` 编排/`forward-auth` 依赖。
- 数据面与身份服务是独立进程：`APISIX` 不嵌入 Host；`cardo-auth` 只读 Redis/调 IdP 内部 resolve，不依赖 Control Plane。Phase 2 已完成，`IdentityEdge` 不再存在。
- 新增目录或分层时，同步在 `docs/平台架构.md` 的结构/实现落点一节登记。

## 9. 前端设计

- 任何前端界面设计、改版、视觉调整动手前，必须先调用 `impeccable` 技能，按该技能的流程产出设计决策，不得凭默认审美直接写页面。
- 视觉方向已于 2026-12-06 确认为**「瑞士信号（日间默认）+ 精密海图（夜间）」**双极系统；页面标题 18px、标准控件 32px、44px 表格行，信息架构为节点/应用商店/部署/网关/身份/审计。权威设计系统见根目录 `DESIGN.md` 与 [Phase 6 页面细节设计规范](docs/Phase6-页面细节设计规范.md)；旧「聚焦操作」与 `.impeccable/surfaces/` 旧契约仅作迁移对照。改版或新视觉方向须重新向项目负责人确认并调用 `impeccable`。
- 旧「石英」视觉与旧页面已迁至 `D:\tmp`，不得直接复用。
- 前端按 feature 分层：面板在 `web/src/panel/{pages,api,hooks,components}/`，门户在 `web/src/portal/{pages,api,hooks,components}/`，跨端复用放 `web/src/shared/`；入口 HTML/TSX 在 `web/panel/` 与 `web/portal/`。单个页面文件不超过约 250 行，复杂表单拆子组件。

## 10. 提交节奏

- 不为单个小修复单独提交。同一主题的多处改动完成并自测通过后，统一提交一次。
- 提交信息按阶段或主题聚合，一次提交对应一个完整可用的改动。
- 未经明确要求不推送到远程仓库。
