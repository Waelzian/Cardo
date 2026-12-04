# Phase 4 契约：Node 与应用商店 v1

> 状态：2026-12-05 已实施；本机已用 Podman 机器上的 Linux Node 验证四件内置系统应用与普通应用升级/回滚，`tools/refactor-phase4-accept.ps1 -Reset` 全部断言通过。
> 目标架构见[平台架构](平台架构.md) §7、§13.2；前置为 Phase 1/1b/2/3。

## 1. 范围

**交付**

- Node 运行态事实：OS/架构、Docker Engine 可用性与版本、`app-deploy` 能力、维护状态；按标签/OS/架构/在线/维护状态放置。
- Agent Docker Engine API：镜像拉取、容器创建/启动/停止/删除、网络、命名卷、健康检查、资源限制、exec 钩子与状态读回；保留 CLI 库存作为降级。
- 应用包：`cardo.dev/v1` manifest、校验、平台签名、不可变版本、内置包种子、Compose 导入预览。
- 部署引擎：不可变修订、计划编译、单节点/标签放置、host 端口冲突、命名卷、受控文件挂载、参数/密钥、安装/升级/回滚/改配置/启停/卸载/手动检查、系统应用双人审批。
- 内置 Cardo 运行栈包：PostgreSQL、Redis、APISIX（etcd + cardo-auth）、Cardo IdP；应用商店页面、部署页面、验收脚本与文档。

**不做**

- 多节点调度/迁移/扩缩容、overlay/分布式存储、自动漂移收敛、备份/恢复。
- Windows 容器：Windows Node 只保留遥测/文件/进程/终端/命令。
- 第三方应用市场、外部作者签名（v1 使用平台签名 + 来源 + 镜像仓库白名单）。
- App Store 与 Gateway Registry 的生命周期联动；部署出的 APISIX 通过 Admin API 注册即可用。

## 2. 模块与数据模型

新增 `Cardo.Apps`（`Host → ControlPlane → Nodes/Apps/Gateway`），表在 `app` schema：

| 表 | 关键字段 | 说明 |
|---|---|---|
| `app.packages` | `slug` 唯一、`source`(builtin/uploaded)、`system`、`current_version_id`、软删除 | 包逻辑条目 |
| `app.package_versions` | `version` SemVer、`manifest_json` **text**、`manifest_sha256`、`signature` | 不可变版本；manifest 必须原样保存，jsonb 会重排键破坏签名 |
| `app.deployments` | `package_id`、`node_id`、`placement_mode/tags`、`target_revision_id`、`applied_revision_id`、`status`、`health` | 单节点期望状态 |
| `app.deployment_revisions` | `number`、`package_version_id`、`plan_template_json`、`config_json`、`secrets_ciphertext`、`content_hash`、`reason` | 不可变修订；模板只含 `${param:key}` 占位 |
| `app.deployment_operations` | `action`、`status`、请求/审批人、`expires_at`、`error` | 同一部署同时只允许一个活动操作（部分唯一索引） |
| `app.deployment_steps` | `phase`、`status`、`message` | 代理执行步骤留痕 |
| `app.deployment_ports` | `(node_id,protocol,host_port)` 唯一 | host 端口占用 |

Node/ServerControl 侧：

- `server.servers.maintenance_mode`；`server.server_agents` 增加 `docker_available/docker_version/docker_api_version/docker_os`（EF 迁移、Dapper 读写）。
- `INodeDirectory`（放置候选）、`INodeAgentGateway`（发送计划/检查请求）、`IAppDeploymentBridge`（结果回传/重连恢复）、`INodeDeletionGuard`（仍有活动部署时拒绝删节点）。

## 3. 应用包 manifest v1

```yaml
apiVersion: cardo.dev/v1
kind: Application
metadata:
  slug: cardo-idp
  name: Cardo IdP
  version: 0.1.0
  description: ...
  system: true
  vendor: Cardo
spec:
  containers:
    - name: idp
      image: cardo/idp:dev
      command: []
      args: []
      env:
        - name: Idp__Issuer
          fromParameter: issuer
      ports:
        - name: http
          containerPort: 5081
          defaultHostPort: 15081
      volumes:
        - name: keys
          containerPath: /var/lib/cardo/keys
      files:
        - path: /usr/local/apisix/conf/config.yaml
          content: |
            ...
          mode: 420          # 十进制表示的八进制 0644
      resources: { cpus: 1.0, memoryBytes: 536870912 }
      healthCheck:
        command: ["bash","-c","exec 3<>/dev/tcp/127.0.0.1/5081"]
        intervalSeconds: 10
        timeoutSeconds: 3
        retries: 8
        startPeriodSeconds: 15
  parameters:
    - key: issuer
      label: Issuer
      type: string
      required: true
      default: http://127.0.0.1:15081
    - key: postgresConnectionString
      label: PostgreSQL 连接串
      type: secret
      required: true
  dependsOn: [postgresql, redis]
  constraints:
    os: linux
    arch: [amd64, arm64]
    tags: []
  hooks:
    postStart: []
    preStop: []
```

- 镜像必须带 tag/digest，且 repository 命中 `AppStore:AllowedRegistries`。
- `files` 只接受容器内绝对路径；Agent 写入受控目录后只读挂载，单文件 ≤256KiB、单包总量 ≤2MiB。
- secret 参数不能有默认值；YAML 标量可用字符串形式（`"5081"`、`true`）表达数字/布尔。
- 签名：平台 ECDSA P-256 私钥（`platform_settings`，Data Protection 加密）对规范化 JSON 签名；载荷前缀 `cardo-app-package-v1`。读取版本时验签。
- Compose 导入只做转换预览：services/image/entrypoint/command/environment/ports/volumes/healthcheck/depends_on/deploy.resources；bind mount、swarm secret/config、外部网络直接报错。

## 4. 运行时计划与执行

`PlanTemplateJson` 保存 `cardo.dev/plan/v1`：

```json
{
  "deploymentId": "...", "revisionId": "...", "revisionNumber": 1,
  "action": "apply", "network": "cardo-app-<short>",
  "containers": [{
    "name": "cardo-app-<short>-idp", "alias": "idp", "sharedAlias": "idp-system-idp",
    "image": "...", "command": [], "args": [], "env": {"K":"${param:key}"},
    "ports": [{"name":"http","containerPort":5081,"hostPort":15081,"protocol":"tcp"}],
    "mounts": [{"volume":"cardo-app-<short>-keys","containerPath":"/var/lib/cardo/keys","readOnly":false}],
    "files": [{"containerPath":"...","content":"...","mode":420}],
    "resources": {"cpus":1.0,"memoryBytes":536870912},
    "healthCheck": {"command":["..."],"intervalSeconds":10,"timeoutSeconds":3,"retries":8,"startPeriodSeconds":15},
    "labels": {"cardo.app.deployment":"...","cardo.app.revision":"...","cardo.app.container":"idp"}
  }],
  "hooks": {"postStart":[],"preStop":[]}
}
```

- 每个部署创建专属 bridge 网络 `cardo-app-<short>`，并额外接入节点共享网络 `cardo-apps`；共享网络别名 `sharedAlias` 为 `<部署名>-<容器名>`，供跨应用连接（如 IdP → PostgreSQL/Redis）。共享网络不随单个部署删除。
- 下发前才把 `config_json` 与解密后的密钥渲染进模板；渲染结果不落库、不进日志。
- Agent apply：校验计划 → ensure 网络/镜像/卷 → 写受控文件 → preStop → 停/删旧容器 → 创建/启动 → postStart → inspect。失败时清理本次新建容器并返回步骤与错误。
- remove 默认保留命名卷；`purgeVolumes=true` 才删除。stop/start 按标签操作现有容器。check 由控制面发 `InspectAppDeployment` 请求并比较期望/实际。

## 5. 状态与审批

- 部署：`pending_approval/deploying/running/stopped/failed/removing/removed`；健康：`unknown/healthy/degraded/offline`。
- 操作：`pending_approval/queued/running/succeeded/failed/rejected`。系统应用（`package.system=true`）的所有生命周期动作先待审批；申请人不能自批；24h 过期自动拒绝。非系统应用直接排队。
- 批准时才切换目标修订与端口占用；拒绝保留旧目标。`app.deployment_operations_active` 部分唯一索引保证并发安全。
- 后台泵每 15s：过期审批、超时操作（默认 60min）、补发 queued；Agent Hello 时补发该节点 queued 操作。

## 6. API 与权限

```text
GET  /api/apps/packages?search=&system=&page=&pageSize=
GET  /api/apps/packages/summary
GET  /api/apps/packages/{id}
POST /api/apps/packages                       # 发布 manifest
PUT  /api/apps/packages/{id}                  # 普通包元数据
DELETE /api/apps/packages/{id}
POST /api/apps/packages/import/compose
GET  /api/apps/packages/signing-key
GET  /api/apps/placement-nodes?tags=&environmentId=
GET  /api/apps/deployments?nodeId=&status=&search=&page=
GET  /api/apps/deployments/{id}
POST /api/apps/deployments
POST /api/apps/deployments/{id}/operations    # upgrade/reconfigure/rollback/start/stop/remove
GET  /api/apps/deployments/{id}/operations
POST /api/apps/deployments/{id}/check
POST /api/apps/operations/{id}/approve|reject
```

- 权限：`apps.read`、`apps.write`、`apps.deploy`、`apps.approve`；内置角色 viewer/read、operator/write+deploy、approver/approve。
- 敏感操作：包发布/删除、部署创建与生命周期动作 `Mfa`；审批 `Reauth`（密码登录可达）。
- 错误码：`invalid_manifest`、`image_not_allowed`、`node_not_eligible`、`node_unsupported`、`node_maintenance`、`port_conflict`、`parameter_invalid`、`dependency_not_running`、`dependency_in_use`、`operation_in_progress`、`self_approval_forbidden`、`approval_expired`、`package_in_use`、`node_has_deployments`。

## 7. 内置包与镜像

| 包 | 镜像 | 说明 |
|---|---|---|
| `postgresql` | `docker.io/library/postgres:17` | `POSTGRES_DB=cardo_idp`，命名卷 `/var/lib/postgresql/data`，默认 host 15432 |
| `redis` | `docker.io/library/redis:7.4-alpine` | requirepass + AOF + noeviction，命名卷 `/data`，默认 host 16379 |
| `apisix` | `docker.io/apache/apisix:3.21.0-debian` + `quay.io/coreos/etcd:v3.5.36` | 生成 config.yaml（allow_admin 0.0.0.0/0，admin key 参数化），内置 `cardo-auth.lua` 并加入插件列表；默认 host 19080/19180 |
| `cardo-idp` | `cardo/idp:dev`（本机构建） | Development 环境（演示镜像无 DP 证书） + PostgreSQL/Redis 连接串 + 内部令牌 + 面板客户端密钥；命名卷 `/var/lib/cardo/keys`；默认 host 15081 |

- 种子按 `slug+version` 幂等；APISIX 的卡插件内容在种子时把仓库 `deploy/apisix/plugins/cardo-auth.lua` 嵌入 YAML 块标量后再签名。
- IdP 镜像：`dotnet publish src/Cardo.IdpHost -c Release -o deploy/out/idp` 后 `podman build -f deploy/images/idp.Dockerfile`。生产应替换为带 Data Protection 证书的镜像并移除 Development 环境。

## 8. 界面

- `/apps` 应用商店：三格摘要、搜索/来源筛选、语义表格、发布与 Compose 导入。
- `/apps/packages/:id` 包详情：版本表、manifest、部署入口、删除。
- `/apps/packages/:id/deploy` 四步向导：版本 → 参数/密钥 → 节点（手动/标签）与 host 端口 → 核对。
- `/apps/deployments` 与 `/:id`：状态/健康、目标/已应用修订、修订、操作（含步骤与审批）、容器与最近检查；升级/改配置/回滚/启停/卸载/检查。
- 沿用「聚焦操作」；新增 `types/apps.ts`、`api/apps.ts`、`i18n/apps.ts`；外壳 add `/apps` focus mode、Rail「应用商店」分组与面包屑。

## 9. 验收

`tools/refactor-phase4-accept.ps1`：

1. 启动 Host/IdP（或复用）、Podman 机器与 Docker 兼容 socket；构建并运行 Linux Agent 容器（挂 socket 与 `/var/lib/cardo/apps`）。
2. 创建隔离环境与节点；等待 `app-deploy` 在线；发布 whoami 1.0.1/1.1.1 与 Compose 导入。
3. 依次部署 PostgreSQL/Redis/APISIX/IdP：系统包进入待审批，第二账号批准；断言 `pg_isready`、`redis-cli ping`、APISIX Admin 200、IdP `/health` 200。
4. 部署 whoami：无需审批；HTTP 200；升级后响应名称变化；回滚恢复；stop/start；check 无差异。
5. 断言端口冲突 409、维护节点被放置过滤、依赖未运行被拒绝、删除部署后容器消失且命名卷保留。
6. 审计事件与权限（viewer 只读、approver 只能审批）。

## 10. 实施记录（2026-12-05）

- 迁移：`Phase4AppStore`（app schema、维护状态、server_agents Docker 列）、`AppManifestText`（manifest_json jsonb → text，避免签名被重排）、IdP `Phase4AppPermissions`（operator/approver 角色与 apps.* 权限）。
- 已修复的实施问题：Package↔Version 循环 FK 需先插版本再回写当前指针；YAML 标量需宽松 JSON 转换器；Podman 的 Docker 兼容层 not-found 无标记需按错误文本识别；跨应用连接改用节点共享网络 `cardo-apps` 与 `sharedAlias`；APISIX Admin 需 `allow_admin: 0.0.0.0/0`；IdP 演示包需要 Development 与内部令牌/面板密钥。
- 本机验证：四件内置系统应用 + whoami 安装/升级/回滚/启停/检查全部通过。
