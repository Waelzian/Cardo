# 原生字段补丁与原生资源

> 状态：accepted（2026-11-27）。已按 [M2.7 Phase 3](../archive/M2.7-实施与审计.md) 实施（2026-11-28）。修订 ADR-0026「不使用 service/plugin_config、不暴露原始 JSON」的边界。

## 背景

ADR-0026 要求每个用户可见对象对应唯一 APISIX 资源，并明确不做 `service`、`plugin_config`、`protos`、原始 JSON。这个边界让发布/漂移/补偿可解释，但也导致：APISIX 新增字段、长尾对象和自定义插件所需的配置无法使用，每加一项能力都要改编译器。

产品定位是通用网关，需要一个受控逃生口，同时不破坏受管模型的可解释性。

## 决定

- **原生字段补丁（nativePatch）**：受管资源（接入规则、上游、证书、调用方、全局插件、插件元数据）可附加 JSON 补丁，编译时合并进 APISIX body。
  - 保护字段不可覆盖：`id`、`labels`、`plugins.forward-auth`、`plugins.key-auth`、`plugins.consumer-restriction`、`plugins.traffic-split`、`plugins.proxy-rewrite` 系统段、`upstream_id`。
  - 合并后调用 APISIX `schema/validate`；未知字段给警告；UI 折叠为「高级字段（JSON）」。
- **原生资源（native resources）**：第一期限定 `service`、`plugin_config`、`proto`；后续按需扩展 `secrets`、`graphql_cost_decorations`。
  - 与受管资源同一套发布/观测/漂移/回滚；`cardo_owner=native` 标签区分。
  - 同一 `(kind, id)` 不能同时是受管与原生，编译期阻断。
  - 原生资源支持 `native_resource_secrets`（字段路径 + 密文），UI 脱敏回显。
- **高级模式**：`gateway.write` + MFA + 部署级 `nativeResourcesEnabled`（默认关）；所有变更审计；文档明确「逃生口，不是默认路径」。

## 考虑过的替代方案

- **继续严格模型、每字段写编译器**：可解释性最好，但无法覆盖 APISIX 长尾，违背通用网关目标。否决。
- **默认开放原始 APISIX JSON 编辑**：能力最全，但对账/漂移/补偿失去可解释期望值，且容易破坏身份与标签。否决；改为受控高级模式。
- **只做原生资源、不做字段补丁**：新对象可以，但受管资源的未建模字段仍要改代码。否决；两者都保留。

## 后果

- 新增 `gateway.resource_patches`、`gateway.native_resources`、`gateway.native_resource_secrets`；快照/发布/漂移新增 native 资源与 patch 合并逻辑。
- ADR-0026 的「不使用 service/plugin_config、不暴露原始 JSON」被本 ADR 修订为「默认不使用；受控高级模式允许」。
- 能力矩阵需要重写 `service`/`plugin_config`/`protos`/`grpc-transcode` 的支持方式；原生资源可能绕过 Cardo 身份，必须高级模式 + 审计。
- 两个真源（受管/原生）需要冲突检测与迁移工具。
