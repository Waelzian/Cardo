# 应用商店：Cardo manifest + Docker Engine API + 双人审批

> 状态：accepted（2026-12-05）。Phase 4 实施；契约见[Phase 4 契约](../重构-Phase4-Node与应用商店契约.md)。

## 背景

目标架构要求 Cardo 成为基础设施纳管平台：Node 是通用算力，App Store 在节点上部署 Cardo 运行栈与普通应用。现有 Node Agent 只有 `podman/docker` CLI 的容器启停与库存，没有镜像/卷/网络/健康检查能力，也没有应用包与部署修订模型。第一版必须避免做通用调度器，同时保证系统应用（IdP/APISIX/Redis/PostgreSQL）的生命周期动作有额外保护。

## 决定

1. **应用包格式**：`cardo.dev/v1` Cardo 自定义 manifest；Docker Compose 仅作为导入格式转换预览，不作为运行时编排器。镜像必须带 tag/digest 且命中仓库白名单。
2. **执行器**：Node Agent 使用 Docker Engine API（moby 官方 Go 客户端），不通过 CLI 解析容器状态；Podman 通过 Docker 兼容 socket 在开发/验收环境使用。Windows Node 不做容器部署。
3. **单节点、host 端口、命名卷**：v1 不做 overlay/分布式存储；每个部署创建专属 bridge 网络，并额外接入节点共享网络 `cardo-apps`，以 `<部署名>-<容器名>` 稳定别名支持跨应用连接（IdP → PostgreSQL/Redis）。共享网络不随部署删除。
4. **不可变修订与密钥**：每次安装/升级/改配置/回滚生成不可变修订；模板只存 `${param:key}` 占位，非敏感值存 `config_json`，敏感值用 Data Protection 加密；下发前才渲染，明文不落库/日志。回滚复制历史修订的配置与密钥。
5. **系统应用双人审批**：`package.system=true` 的生命周期动作先 `pending_approval`，申请人不能自批，24h 过期；审批权限 `apps.approve` + Reauth；非系统应用直接排队。
6. **签名与来源**：版本发布时由平台 ECDSA P-256 私钥签名完整规范化 manifest；v1 不做外部作者签名，`source` 记录 builtin/uploaded，镜像白名单限制来源。`manifest_json` 使用 text 列保存，jsonb 会重排键破坏签名。
7. **单写者与并发**：同一部署同时只允许一个活动操作（部分唯一索引）；节点 host 端口 `(node_id,protocol,host_port)` 唯一；后台泵负责过期审批、操作超时与排队补发；Agent 重连时补发该节点 queued 操作。
8. **手工检查而非自动收敛**：v1 的 `POST /check` 比较期望修订与实际容器；自动漂移收敛留到 Phase 5，与网关一致。
9. **内置包**：PostgreSQL、Redis、APISIX（含 etcd、cardo-auth）、Cardo IdP；IdP 演示镜像使用 Development 以允许无证书密钥环，生产替换为带 Data Protection 证书的镜像。
10. **不做**：多节点调度/迁移/扩缩容、overlay、备份恢复、第三方应用市场、App Store 与 Gateway Registry 的生命周期联动。

## 考虑过的替代方案

- **直接以 Docker Compose 为运行时格式**：语义受 Compose 限制，且无法表达节点约束/参数/密钥/审批；否决。
- **复用 Gateway Release/Snapshot 表**：网关快照是 APISIX Admin API 资源 + 补偿，容器部署语义不同；只复用模式，不复用表。
- **每个部署完全隔离网络**：跨应用连接（IdP → PostgreSQL/Redis）需要 host 端口，而 Podman-on-Windows 的发布端口在容器内不可达；改用节点共享网络 + 稳定别名。
- **自动升级/自动收敛**：与 Phase 3 暂缓自动漂移收敛的决策一致，v1 由人确认。
- **外部作者签名**：增加密钥分发与信任管理；v1 用平台签名 + 镜像白名单 + 双人审批覆盖风险，后续再评估。

## 后果

- 新增 `Cardo.Apps`、`app` schema、Node 运行态 Docker 列与 `app-deploy` 能力；Agent 新增 Docker Engine API 执行器与共享网络。
- 系统应用部署依赖同节点已运行的依赖包；连接串由操作者用 `sharedAlias` 填写，UI 显示端口与容器事实。
- IdP/APISIX 内置包是 Cardo 运行栈的第一方包；生产使用需替换镜像/证书/密钥。
- 人工审批与手工检查增加操作步骤，但避免单节点 v1 出现不可控自动变更。
