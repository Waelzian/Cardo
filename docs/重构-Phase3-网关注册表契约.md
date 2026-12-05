# Phase 3 契约：Gateway Registry（网关注册表）

> 状态：2026-12-05 已实施，`tools/refactor-phase3-accept.ps1` 自动验收通过；方案确认记录见 §10。
> 目标架构见[平台架构](平台架构.md) §6、§13.2；Phase 1/1b/2 已验收，本阶段以 Phase 2 的 `cardo-auth` 与 RoutePolicy 编译为前置。
> 本文件是 Phase 3 的实现与验收口径，不替代[平台架构](平台架构.md)的长期架构描述。
> 2026-12-05 后续变更：证书中心已上移为平台模块，网关只保留 TLS 绑定；`certificatePushEnabled` 的语义仍适用，但 ACME 证书创建与绑定入口见[证书中心与网关绑定契约](证书中心与网关绑定契约.md)与 [ADR-0051](adr/0051-certificate-center-and-gateway-tls-binding.md)。

## 1. 范围

**交付**

- 网关类型 `managed` / `external`，以及注册字段：声明 `cardo-auth` 版本、证书推送开关。
- 能力模型：配置下发、发布、漂移收敛、插件安装、证书推送、代理入网、注销方式；服务端强制校验，界面按能力禁用动作。
- 跨环境注册表页与只读查询 API；既有环境/实例页补充类型、能力与探测结果。
- External 行为：漂移只报告、禁止 reconcile/fix、禁止插件安装与代理入网、注销仅移除注册。
- Managed 行为：保留现有发布、漂移、插件安装、证书推送与注销清理能力。
- `cardo-auth` 装载探测、声明版本校验与兼容提示。
- EF 迁移、文档、`tools/refactor-phase3-accept.ps1`。

**不做**

- 不做 APISIX 安装/升级/扩缩容与 Node 编排（Phase 4 App Store）。
- 不做自动漂移收敛（按负责人决策暂缓到 Phase 5，与告警/观测一起做）。
- 不做网关日志/指标读取能力（Phase 5）。
- 不重命名 `GatewayDeployment` / `control.gateway_deployments`；目标架构中的 `Gateway` 在本阶段由该实体承载，Phase 6 收口时统一改名。本阶段新增的 API、服务与界面文案使用“网关实例 / 注册表”语义，不新增第二套持久化模型。
- 不保留存量网关注册数据：迁移只保证 schema 可用并为旧行提供默认值，不作为产品升级兼容承诺；本机验收前可清空 gateway schema 重新注册。

## 2. 注册表模型

### 2.1 类型

| 值 | 含义 | 生命周期归属 |
|---|---|---|
| `managed` | Cardo 纳管的网关实例 | Cardo 负责插件安装、证书推送、漂移收敛与注销清理；APISIX 安装/升级在 Phase 4 交给 App Store |
| `external` | 运营方自管的网关实例 | 运营方负责 APISIX、插件与资源清理；Cardo 只下发配置、探测健康与报告漂移 |

- 类型是注册属性，不是权限系统的替代；所有写操作仍先过权限与能力位。
- 新注册默认建议选 `external`；`managed` 用于 Cardo 可执行插件/证书/清理动作的实例。创建接口缺省 `kind` 时按 `managed` 处理，兼容现有脚本。

### 2.2 新增字段

`control.gateway_deployments`：

| 字段 | 类型 | 说明 |
|---|---|---|
| `kind` | varchar(20) not null default `managed` | `managed` / `external`，带 check constraint |
| `certificate_push_enabled` | boolean not null default `true` | 是否允许证书中心向该网关推送 ACME/续期系统证书；手工证书发布不受此开关限制 |
| `cardo_auth_version` | varchar(50) null | 声明版本；managed 未填时取 `Gateway:CardoAuth:PluginVersion`，external 由注册人填写，可空 |

`gateway.deployment_capabilities`：

| 字段 | 类型 | 说明 |
|---|---|---|
| `cardo_auth_present` | boolean null | 最近一次成功探测的插件清单中是否装载 `cardo-auth`；探测失败保留旧值 |

`DeploymentCapability` 继续承载 APISIX 版本与插件目录；不把能力位写进数据库，避免与 `kind`、开关产生第二份真相。能力由 `GatewayCapabilityPolicy` 在读取时计算。

### 2.3 能力矩阵

| 能力 | Managed | External | 服务端强制点 |
|---|---|---|---|
| `configure` 配置下发 | ✓ | ✓ | 发布/对账管道 |
| `publish` 发布 | ✓ | ✓ | `ReleaseService` |
| `reconcile` 漂移收敛 | ✓ | ✗ | `ReconcileService` |
| `fixDrift` 单项修复 | ✓ | ✗ | `DriftDispositionService.FixAsync` |
| `pluginInstall` 插件安装 | ✓（开关开启且有代理） | ✗ | `PluginInstallationService` |
| `certificatePush` 证书推送 | ✓（默认开） | 可选（默认关） | `CertificateSyncReleaseService`、ACME/续期任务 |
| `agentEnroll` 代理入网 | ✓ | ✗ | `GatewayAgentService` |
| `deregisterMode` 注销方式 | `purge` | `registry_only` | `DeploymentOfflineService` |

### 2.5 与目标架构接口的映射

[平台架构](平台架构.md) §6.2 要求 `IGatewayConfigurator` / `IGatewayObserver` / `IGatewayLifecycle` 分层。本阶段不新增空壳接口，按现有真实执行路径映射：

| 目标接口 | Phase 3 承载 | 说明 |
|---|---|---|
| `IGatewayConfigurator` | `IGatewayDataPlane` + `ReleaseService` / `ReconcileService` | 两种类型都只经 Admin API 下发；发布/补偿/读回不变 |
| `IGatewayObserver` | `DeploymentProbeService`、`CapabilityProfileService`、`DriftService`、`GatewayRegistryService` | 探测、插件事实、漂移与注册表读模型 |
| `IGatewayLifecycle` | `PluginInstallationService`、`GatewayAgentService`、`DeploymentOfflineService` | External 的不支持动作由 `GatewayCapabilityPolicy` 显式拒绝 |

后续若出现第二个数据面实现或需要统一门面，再抽 `IGateway*` 接口；现在抽接口只会把同一套调用再包一层。

能力响应（`DeploymentSummary.capabilities` 与注册表条目共用）：

```json
{
  "configure": true,
  "publish": true,
  "reconcile": false,
  "pluginInstall": false,
  "certificatePush": false,
  "agentEnroll": false,
  "deregisterMode": "registry_only"
}
```

说明：

- `pluginInstall` 只表达“允许通过 Cardo 安装插件”；是否有在线代理由注册表条目的 `agentCount/onlineAgentCount` 另行展示，服务端仍按现有代理可用性校验。
- `certificatePush` 对 external 是显式 opt-in；开启后 Cardo 会把 ACME/续期系统证书推送到运营方网关，界面需二次确认文案。
- 不暴露 `logRead` / `metricsRead`：对应能力在 Phase 5 才实现，避免出现“有开关无行为”的占位。

## 3. 服务端强制

### 3.1 能力策略

新增 `GatewayCapabilityPolicy`（`src/Cardo.GatewayControl/Services/GatewayCapabilityPolicy.cs`）：

```csharp
public enum GatewayOperation
{
    Reconcile,
    FixDrift,
    PluginInstall,
    AgentEnroll,
    CertificatePush,
}

public static class GatewayCapabilityPolicy
{
    public static GatewayCapabilities For(GatewayDeployment gateway);
    public static void Ensure(GatewayDeployment gateway, GatewayOperation operation);
}
```

`Ensure` 不满足时抛 `BusinessErrorException(409, "capability_not_supported", message, details: { operation, kind })`。消息按操作给出可执行说明，例如：

- Reconcile/FixDrift：`外部网关只报告漂移，不执行自动或人工收敛；请由运营方处理。`
- PluginInstall：`外部网关的插件由运营方安装，Cardo 不代为安装或回滚。`
- AgentEnroll：`外部网关不能注册 Cardo 网关代理。`
- CertificatePush：`该网关未开启证书推送能力。`

### 3.2 强制点

| 入口 | 新增校验 |
|---|---|
| `ReconcileService.ReconcileAsync` | `Ensure(Reconcile)` |
| `DriftDispositionService.FixAsync` | 加载部署并 `Ensure(FixDrift)`；孤儿删除与转 reconcile 两条分支都先校验 |
| `PluginInstallationService` 的安装、卸载、设置、回滚、校验、重试 | `Ensure(PluginInstall)`；同时保留现有 `PluginInstallationsEnabled` 与代理校验 |
| `GatewayAgentService.CreateEnrollmentTokenAsync` / `EnrollAsync` | `Ensure(AgentEnroll)` |
| `CertificateSyncReleaseService.CreateAsync` | `Ensure(CertificatePush)` |
| `CertificateService` 的 ACME 签发、`CertificateRenewalService`、`AcmeIssuanceQueue`、`CertificateSyncRetryService` | 推送前 `Ensure(CertificatePush)` |
| `DeploymentOfflineService.OfflineAsync` | 按 `kind` 分支：managed 清理数据面；external 仅注销 |
| `DeploymentService.UpdateCredentialsAsync` | 不限制；external 由运营方轮换后更新 Cardo 存储的 key |
| 发布、预检、回滚、克隆、备份/恢复、原生资源、不安全插件 | 不新增能力限制，仍按现有权限与审批执行 |

`DeploymentService.ProbeAsync` 拆为 `DeploymentProbeService`，探测对两种类型都开放；探测结果写健康、插件目录与 `cardo_auth_present`。

## 4. 关键行为

### 4.1 注册与编辑

- 创建网关实例时写入 `kind`、`certificate_push_enabled`、`cardo_auth_version`；managed 未填 `cardo_auth_version` 时取平台配置，external 可空。
- 名称、Admin URL、数据面地址、排序仍走现有 `PUT /api/gateway/deployments/{id}`；类型、证书推送、声明版本走独立注册表端点，避免两个入口互相覆盖。
- 创建/变更类型、证书推送开关写审计；审计只记录前后值与操作者，不记录密钥。

### 4.2 类型切换

`managed → external`：

1. 有 Queued/Applying 发布、活跃租约或 Pending/Running/RollingBack 插件安装时返回 409 `registry_change_blocked`。
2. `plugin_installations_enabled` 置 false。
3. 该网关下 active 代理置 `revoked`，Queued/Claimed 代理命令置 `canceled`；保留代理与安装历史。
4. 不删除数据面资源，不自动注销；后续由操作者决定是否注销。

`external → managed`：

1. 同样的忙碌检查。
2. 不改插件安装开关（保持 false，需操作者显式开启）。
3. 不自动创建代理；需重新生成入网 token。

两种切换都要求 `gateway.write` + 再认证，写 `gateway.registry.updated` 审计。

### 4.3 External 注销

- `POST /api/gateway/deployments/{id}/offline` 与 `DELETE` 对 external 走 `registry_only`：
  1. 获取部署租约，阻止并发发布；
  2. 将 open 漂移报告置 resolved；
  3. 软删除部署并写 `gateway.deployment.deregistered` 审计；
  4. **不读取凭据、不访问 Admin API、不删除任何数据面资源**。
- Managed 保持现行为：校验凭据与 APISIX 可达，逆序删除受管资源，软删除并写 `gateway.deployment.offlined`。
- 界面按钮与确认文案按类型区分：external 为“注销”，managed 为“下线”。

### 4.4 漂移

- 后台 `DriftPollingService` 对两种类型都继续轮询；external 只写报告与观测，不提供 reconcile/fix。
- 新增手动检查 `POST /api/gateway/deployments/{id}/drift/check`（`gateway.write`），对两种类型开放，用于验收与“立即检查”按钮；有活跃发布/租约时返回 409 `deployment_busy`，APISIX 不可达时返回 200 且 `ok=false`。
- 外部网关的漂移页、详情页显示“仅报告”说明；reconcile 与 fix 按钮隐藏或禁用。
- 自动收敛不在本阶段；托管网关仍为人工 reconcile。

### 4.5 证书推送

- `certificate_push_enabled` 只控制系统生成的证书（ACME 签发、自动续期、失败重试、系统发布）；手工证书的创建、编辑与随普通发布下发不受影响。
- 关闭时 ACME 入口返回 409 `certificate_push_disabled`，续期任务跳过并记录；重新开启后按现有续期/重试机制恢复。
- External 开启推送前，界面提示“将把 ACME 证书与私钥推送到运营方网关”；私钥仍只经 Admin API 传输，不进日志/审计。

### 4.6 cardo-auth 装载与版本

- 探测 `GET /apisix/admin/plugins?all=true` 时记录 `cardo-auth` 是否在 HTTP 插件清单中，写 `deployment_capabilities.cardo_auth_present`。
- APISIX 3.21 的插件清单不返回 Lua 插件版本；`cardo_auth_version` 是**声明版本**，不是观测版本。注册表同时展示“声明版本”和“已装载”两个事实，不把声明值伪装成运行时校验结果。
- 兼容提示：
  - `identityMode` 为 `cardo`/`hybrid` 且 `cardo_auth_present=false` → 能力档案/注册表给 blocking 警告；bearer 路由发布仍由现有预检阻断。
  - 声明版本与 `Gateway:CardoAuth:PluginVersion` 不一致 → 警告，不阻断。
  - APISIX 版本矩阵沿用 `ApisixCompatibility`。
- `CardoAuthOptions` 新增 `PluginVersion`（默认 `0.1`），只用于声明默认值与兼容提示。

## 5. API 契约

### 5.1 跨环境注册表

```text
GET /api/gateway/registry
  ?environmentId=&kind=&health=&search=&page=1&pageSize=25
Authorization: gateway.read
```

响应 `PagedResponse<GatewayRegistryEntry>`：

```json
{
  "items": [
    {
      "id": "0198...",
      "name": "预发网关",
      "environmentId": "0198...",
      "environmentName": "预发环境",
      "kind": "external",
      "adminUrl": "http://127.0.0.1:9181",
      "dataPlaneUrl": "http://127.0.0.1:9081",
      "healthStatus": "healthy",
      "healthLatencyMs": 12,
      "healthCheckedAt": "2026-12-05T10:00:00Z",
      "apisixVersion": "3.21.0-debian",
      "cardoAuthVersion": "0.1",
      "cardoAuthPresent": true,
      "identityMode": "cardo",
      "targetReleaseId": "0198...",
      "appliedReleaseId": "0198...",
      "hasOpenDrift": false,
      "agentCount": 0,
      "onlineAgentCount": 0,
      "capabilities": {
        "configure": true,
        "publish": true,
        "reconcile": false,
        "pluginInstall": false,
        "certificatePush": false,
        "agentEnroll": false,
        "deregisterMode": "registry_only"
      },
      "updatedAt": "2026-12-05T10:00:00Z",
      "version": "AAAAAA=="
    }
  ],
  "total": 1
}
```

- `kind`、`health` 非法时返回 400 `invalid_filter`；`environmentId` 不存在返回空列表。
- 排序：环境 `sort_order`、实例 `sort_order`、名称。
- `hasOpenDrift` 取该实例 status=open 的漂移报告是否存在；`agentCount` 只统计 `active` 代理，`onlineAgentCount` 以 `Gateway:PluginAgents:OfflineAfterSeconds` 判定。

单台详情：

```text
GET /api/gateway/registry/{id}
Authorization: gateway.read
```

返回单个 `GatewayRegistryEntry`；不存在或已软删除返回 404。

概览：

```text
GET /api/gateway/registry/summary
Authorization: gateway.read

{ "total": 3, "managed": 2, "external": 1, "healthy": 3, "attention": 0 }
```

### 5.2 修改注册信息

```text
PUT /api/gateway/deployments/{id}/registry
Authorization: gateway.write；RequireSensitiveOperation(Reauth)
```

请求：

```json
{
  "kind": "managed",
  "certificatePushEnabled": true,
  "cardoAuthVersion": "0.1",
  "version": "AAAAAA=="
}
```

响应：`DeploymentSummary`（含更新后的 `capabilities`）。

- `kind` 非法 → 400 `invalid_kind`。
- 忙碌检查失败 → 409 `registry_change_blocked`。
- `version` 缺失/格式错误 → 现有 `missing_version` / `invalid_version`。
- 审计 `gateway.registry.updated`，details 包含 `kind_before/kind_after`、`certificate_push_before/certificate_push_after`、`cardo_auth_version_before/after`。

### 5.3 立即检查漂移

```text
POST /api/gateway/deployments/{id}/drift/check
Authorization: gateway.write
```

成功：

```json
{
  "checkedAt": "2026-12-05T10:00:00Z",
  "ok": true,
  "hasDrift": true,
  "summary": "1 项漂移：0 修改、1 缺失、0 孤儿。",
  "error": null
}
```

不可达：

```json
{
  "checkedAt": "2026-12-05T10:00:00Z",
  "ok": false,
  "hasDrift": false,
  "summary": null,
  "error": "Admin API 探测超时。"
}
```

### 5.4 既有 DTO 变更

`DeploymentSummary` 增加：

- `kind`
- `certificatePushEnabled`
- `cardoAuthVersion`
- `cardoAuthPresent`（bool?）
- `capabilities`（`GatewayCapabilities`）

`CreateDeploymentRequest` 增加（均可选，保持旧脚本可用）：

- `kind`（缺省 `managed`）
- `certificatePushEnabled`（缺省 managed=true / external=false）
- `cardoAuthVersion`（managed 缺省取平台配置）

`DeploymentProbeResponse` 增加：

- `cardoAuthPresent`
- `cardoAuthVersion`（声明值，回显）

`CapabilityProfileResponse` 增加：

- `cardoAuthPresent`
- `cardoAuthVersion`
- `warnings` 中加入“声明版本不一致”和“identityMode 需要 cardo-auth 但未装载”。

### 5.5 错误码

| 代码 | HTTP | 场景 |
|---|---|---|
| `capability_not_supported` | 409 | 外部网关执行 reconcile/fix/插件安装/代理入网；details 带 `operation`、`kind` |
| `registry_change_blocked` | 409 | 类型切换时有活跃发布、租约或插件安装 |
| `invalid_kind` | 400 | 类型不是 managed/external |
| `certificate_push_disabled` | 409 | 证书推送关闭时创建/续期系统证书 |
| `deployment_busy` | 409 | 手动漂移检查时有活跃发布或租约 |
| `invalid_filter` | 400 | 注册表筛选参数非法 |

## 6. 数据迁移

新增 EF 迁移 `GatewayRegistry`：

```text
control.gateway_deployments
  + kind varchar(20) not null default 'managed'
  + certificate_push_enabled boolean not null default true
  + cardo_auth_version varchar(50) null
  + ck_gateway_deployments_kind: kind IN ('managed','external')

gateway.deployment_capabilities
  + cardo_auth_present boolean null
```

- 迁移只为旧行提供默认值；不编写存量数据回填脚本，不承诺旧注册在 Phase 3 后仍可继续使用。
- 本机验收可先运行 `tools/sim-reset.ps1` 清空 `gateway`/`control.gateway_deployments` 相关数据，再重建 A/B 两台实例；`sim-reset` 的 truncate 列表已覆盖现有 gateway 表，Phase 3 不新增表，无需改动该列表。
- 若后续把 `GatewayDeployment` 改名为 `Gateway`，在 Phase 6 单独做机械迁移；本阶段不混入。

## 7. 界面

### 7.1 页面

新增跨环境注册表页：

- 路由 `/gateway/registry`；导航“网关注册表”，放在网关分组首位。
- 顶部筛选：环境、类型、健康、搜索；分页。
- 列表列：名称（含环境）、类型徽标、健康、APISIX 版本、`cardo-auth`（已装载 / 未装载 / 声明版本）、身份模式、发布状态（目标/已生效）、漂移、代理在线数、最后探测。
- 行点击打开注册表详情工作区：
  - 注册信息：类型、Admin URL、数据面地址、声明 `cardo-auth` 版本、证书推送开关；
  - 能力矩阵：配置下发、发布、漂移收敛、插件安装、证书推送、代理入网、注销方式；
  - 运行状态：健康、延迟、最后探测、APISIX 版本、已装载插件事实、代理在线数；
  - 发布与漂移：目标/已生效发布、open 漂移、最近一次检查；
  - 动作：探测、立即检查漂移、修改注册信息、在环境中打开。
- `/gateway/registry` 不显示顶部的环境/实例选择器（页面自带跨环境筛选）。
- “在环境中打开”跳转 `/gateway/environments?env=<env>&dep=<dep>&open=deployment`，环境页读取 `open=deployment` 直接打开实例详情。

### 7.2 既有页面

- 环境与网关实例页：实例列表加类型徽标；新建/编辑弹层分离“注册信息”（类型、证书推送、声明版本）；详情加能力矩阵与“修改注册信息”。
- 漂移页：external 显示“仅报告，由运营方处理”，reconcile/fix 按钮禁用并给出原因。
- 插件包/插件安装入口：external 显示提示并禁用安装、回滚、校验、设置。
- 证书页：`certificatePush=false` 时禁用 ACME 签发/续期入口并说明；手工证书仍可用。
- 注销/下线确认：external 文案强调“只移除 Cardo 注册，不删除 APISIX 资源”；managed 保持现清理语义。

### 7.3 设计流程

按项目契约 §9，动手写界面前调用 `impeccable`，产出并更新 `.impeccable/surfaces/` 中网关方向契约（新增注册表 surface 或扩展 `web-src-pages-gateway.md`）。沿用“聚焦操作”与现有组件（`ResourceTable`、`FocusWorkspace`、`GatewayStatusBadge`、`Button`、`Select`、`EmptyState`），不引入新视觉方向。

### 7.4 文案

- 类型：`托管` / `外部`；页面与徽标不写英文枚举。
- 能力：`配置下发`、`发布`、`漂移收敛`、`插件安装`、`证书推送`、`代理入网`；external 的漂移收敛显示`仅报告`。
- 注销方式：`清理受管资源` / `仅移除注册`。
- `cardo-auth` 保留插件名；版本标注“声明版本”，装载状态标注“已装载/未装载”。

## 8. 验收

### 8.1 环境

- `cardo-apisix`（A，Admin 9180，数据面 9080）与 `cardo-apisix-b`（B，Admin 9181，数据面 9081）已在 `tools/dev-up.ps1` 中启动。
- 运行迁移；如本机存在旧注册，`tools/refactor-phase3-accept.ps1 -Reset` 会清空 gateway/control 数据与两套 APISIX etcd（使用 `CARDO_ETCD_ROOT_PASSWORD`），再重建验收环境。

### 8.2 自动验收 `tools/refactor-phase3-accept.ps1`

1. Break-glass 登录，创建隔离环境“Phase 3 验收”。
2. 在 A 上创建 `managed` 实例，声明 `cardo-auth` 版本 `0.1`；在 B 上创建 `external` 实例，声明版本 `0.1`；探测两台，断言健康为 `healthy`、`cardoAuthPresent=true`。
3. 断言注册表 `GET /api/gateway/registry` 返回两台：managed 的 reconcile/pluginInstall/agentEnroll=true，external 全为 false 且 `deregisterMode=registry_only`。
4. 两台分别创建应用、上游、接入规则并发布；断言发布收敛、Admin API 读回路由存在。
5. A 上直接删除一条受管路由制造漂移；`POST /drift/check`；断言 `hasDrift=true`；`POST /reconcile` 成功；再次检查无漂移，Admin API 路由恢复。
6. B 上直接删除一条受管路由制造漂移；`POST /drift/check`；断言 `hasDrift=true`；`POST /reconcile` 返回 409 `capability_not_supported`；断言 B 的路由仍缺失（只报告，不修复）。
7. B 上请求插件安装设置与代理入网 token，断言均返回 409 `capability_not_supported`；证书推送能力由注册表响应断言为关闭。
8. `PUT /registry` 把 B 改为 `managed`，断言能力位变化；用 reconcile 恢复被删除的路由；再改回 `external`，断言收敛能力关闭。
9. B 注销：断言注册表不再返回 B，但 B 的 Admin API 仍能读到该实例的受管路由（未删除）。
10. A 注销：断言注册表不再返回 A，且 A 的 Admin API 受管路由已删除。
11. 断言 `GET /api/gateway/deployments/{id}/capabilities` 的 `cardoAuthPresent` 与警告符合第 4.6 节。

### 8.3 手工演示

- 注册表页筛选：按类型、健康、环境过滤；行内能力矩阵与禁用态。
- 外部网关的漂移页：reconcile/fix 不可用，文案说明由运营方处理。
- 外部网关的插件/证书入口：相应动作禁用，手工证书仍可创建。
- 托管网关：发布、探测、漂移收敛、插件安装设置与证书推送保持现有行为。

## 9. 实现落点

**数据与合同**

- `src/Cardo.Data/Entities/GatewayDeployment.cs`：`GatewayKinds`、`Kind`、`CertificatePushEnabled`、`CardoAuthVersion`。
- `src/Cardo.Data/Entities/DeploymentCapability.cs`：`CardoAuthPresent`。
- `src/Cardo.Data/Configurations/GatewayDeploymentConfiguration.cs`：列、长度、check constraint。
- `src/Cardo.Data/Migrations/`：`GatewayRegistry` 迁移与模型快照。
- `src/Cardo.GatewayControl/Contracts/DeploymentContracts.cs`、新增 `RegistryContracts.cs`。
- `src/Cardo.GatewayControl/Apisix/CardoAuthOptions.cs`、`src/Cardo.Host/appsettings.json`：`PluginVersion`。

**服务**

- `Services/GatewayCapabilityPolicy.cs`：能力计算与 `Ensure`。
- `Services/GatewayRegistryService.cs`：跨环境列表、注册信息更新、类型切换副作用。
- `Services/DeploymentProbeService.cs`：从 `DeploymentService.ProbeAsync` 拆出；写健康、插件目录、`cardo_auth_present`。
- `Services/DeploymentService.cs`：创建/更新新字段；凭据轮换保持；拆分探测后控制文件长度。
- `Services/DeploymentOfflineService.cs`：external 仅注销分支。
- `Services/ReconcileService.cs`、`Services/DriftDispositionService.cs`：能力强制。
- `Services/PluginInstallationService.cs`、`Services/GatewayAgentService.cs`：能力强制与类型切换副作用。
- `Services/CertificateService.cs`、`Services/CertificateSyncReleaseService.cs`、`Background/CertificateRenewalService.cs`、`Background/AcmeIssuanceQueue.cs`、`Background/CertificateSyncRetryService.cs`：证书推送开关。
- `Services/PluginCatalogService.cs`、`Services/CapabilityProfileService.cs`、`Services/DriftService.cs`：`cardo-auth` 事实、手动检查、警告。
- `GatewayControlModule.cs`：注册新服务。

**端点**

- 新增 `Endpoints/RegistryEndpoints.cs`：`GET /api/gateway/registry`、`PUT /api/gateway/deployments/{id}/registry`。
- `Endpoints/DeploymentEndpoints.cs`：创建请求新字段；探测改由 `DeploymentProbeService`。
- `Endpoints/DriftEndpoints.cs`：`POST /drift/check`。
- 既有端点保持路径不变；权限分别为 `gateway.read`、`gateway.write`，注册信息更新与类型切换加再认证。

**前端**

- `web/src/shared/api/types/gateway.ts`：类型、能力、注册表条目、新字段。
- `web/src/panel/api/gateway.ts`：`registryApi.list/get/update`，部署创建/更新载荷。
- `web/src/panel/pages/gateway/registry/`：页面、表格、筛选、详情、注册信息弹层。
- `web/src/panel/pages/gateway/environments/`：类型徽标、能力矩阵、注册信息入口。
- `web/src/panel/pages/gateway/drift/`、`plugin-packs/`、`certificates/`：外部/证书开关的禁用态与说明。
- `web/src/panel/App.tsx`、`components/shell/Rail.tsx`、`DeploymentScopeSelect.tsx`：路由、导航、隐藏跨环境页的顶部选择器。
- `web/src/shared/i18n/gateway.ts`：中英文文案。
- `.impeccable/surfaces/`：注册表页面方向契约（`impeccable` 流程产出）。

**脚本与文档**

- `tools/refactor-phase3-accept.ps1`。
- 本文件、[开发计划](开发计划.md)、[平台架构](平台架构.md) §6/§13.2、[文档索引](README.md)、[ADR 索引](adr/README.md) 与 ADR-0047（实施时创建）。
- [本机环境](本机环境.md) 补充 A/B 注册表验收说明（如需要）。

## 10. 已确认决策与遗留

2026-12-05 负责人确认：

1. **不保留存量网关注册数据**：不做数据迁移与回填；本机验收可清空 gateway 数据重建。
2. **External 注销仅移除注册**：不删除数据面资源；managed 保持清理语义。
3. **自动漂移收敛暂缓到 Phase 5**：Phase 3 只做“managed 人工 reconcile、external 禁止 reconcile”。
4. **新增跨环境注册表页**：`/gateway/registry`，不把跨环境视图塞进现有环境页。

遗留到后续阶段：

- APISIX 安装/升级/扩缩容与 Node 编排（Phase 4）。
- 自动漂移收敛、网关日志/指标读取、Redis/IdP 链路健康（Phase 5）。
- `GatewayDeployment` → `Gateway` 的机械改名与 IA 统一（Phase 6）。

## 11. 实施落点与验收记录（2026-12-05）

**已实施**

- 数据：`GatewayDeployment.Kind` / `CertificatePushEnabled` / `CardoAuthVersion`，`DeploymentCapability.CardoAuthPresent`；迁移 `GatewayRegistry`。
- 能力：`GatewayCapabilityPolicy` 统一计算并在 reconcile、fix、插件安装、代理入网、证书推送、注销入口强制；外部网关拒绝时返回 409 `capability_not_supported`，details 带 `operation` 与 `kind`。
- 注册表：`GatewayRegistryService`、`GET /api/gateway/registry`、`GET /api/gateway/registry/summary`、`GET /api/gateway/registry/{id}`、`PUT /api/gateway/deployments/{id}/registry`。
- 探测：`DeploymentProbeService` 从 `DeploymentService` 拆出；探测写健康、插件目录与 `cardo_auth_present`。
- 漂移：`POST /api/gateway/deployments/{id}/drift/check`；漂移读写持有部署租约，避免后台轮询与人工检查并发。
- 证书：ACME/续期/系统发布统一检查证书推送开关；手工证书与普通发布不受影响。
- 注销：外部网关只移除注册并吊销代理/取消在途命令；托管网关保持清理受管资源。
- 界面：`/gateway/registry` 跨环境注册表页（摘要、筛选、表格、详情、注册信息弹层）；环境/实例页补类型、能力矩阵、注册信息入口与外部“注销”文案；漂移/插件/证书页补外部与证书推送禁用说明。注册表页不挂载环境/实例 scope，进入 focus mode。
- 文档：ADR-0047、文档索引、开发计划、平台架构进度。

**验收中发现并修复**

- `gateway.drift.detected` 审计把中文摘要直接写入 `platform.audit_events.detail`（jsonb），首次创建漂移报告时 500。修复为 `{"summary":"..."}` JSON 序列化。
- 人工漂移检查与后台轮询可能并发写 drift/observed 行；`CheckAsync` 与 `PollAsync` 均改为持有 `ClusterLeaseStore` 租约。
- 注册表页最初仍挂载环境/实例 scope，URL 被写入 `?env=&dep=` 且点击行不稳定；`AppShell` 已对 `/gateway/registry` 关闭 scope 并纳入 focus mode。

**验收**

- `powershell -NoProfile -File tools/refactor-phase3-accept.ps1 -Reset`：全部断言通过。
- 覆盖：A 托管 / B 外部注册与探测、能力位、双端发布读回、托管漂移人工收敛、外部漂移只报告、外部插件/代理拒绝、类型切换、外部注销保留资源、托管注销清理资源。
- 本机验收使用 `-Reset` 清空并重建 gateway 数据；未保留旧注册。
