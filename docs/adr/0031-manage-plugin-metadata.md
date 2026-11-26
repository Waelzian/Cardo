# 托管 APISIX plugin_metadata

> 状态：accepted（2026-11-25）。M2.6 实施；先按“暂不托管”评估，负责人决定全量托管后改写。

## 背景

`plugin_metadata` 是 APISIX 的实例级插件全局配置（Admin API `PUT /apisix/admin/plugin_metadata/{plugin}`），每个插件在每个网关实例上只有一份，不属于路由、消费者或全局规则。APISIX 3.21 实测 109 个 HTTP 插件中有 27 个带 `metadata_schema`；面板目前只记录“是否存在”，不托管内容，能力矩阵将这些插件标为“部分支持”。

按本机 3.21 schema 盘点当前面板支持的 23 个带元数据插件：17 个 logger 的 `max_pending_entries`/`log_format`/`log_format_extra` 全局默认，`limit-count` 与 `graphql-limit-count` 的响应头名称，`cors.allow_origins` 引用表，`prometheus.disabled_labels`，`oas-validator.spec_url_ttl`，`datadog.constant_tags/port`，`loggly.host/protocol/port`。`chaitin-waf.nodes` 必填，缺元数据完全不可用（M7 WAF 范围）。

初版评估建议暂不托管，负责人 2026-11-25 决定现在全量托管，作为 M2.6 在 M3 之前交付。

## 决定

- **资源归属**：部署级资源，快照 `kind=plugin_metadata`，稳定 ID 为插件名；唯一键 `(deployment_id, plugin_name)`，不跨部署共享。
- **可配置范围**：只列该部署已装载、面板目录允许、且探测到 `metadata_schema` 的插件；`_meta`（含 `pre_function` 等代码钩子）递归剔除并拒绝提交。
- **探测升级**：`gateway.plugin_catalog` 保存 `metadata_schema` 原文（当前只有布尔标记），目录哈希纳入元数据 schema，升级 APISIX 后重新探测即可发现变化。
- **全链路集成**：元数据进入快照、发布、补偿、读回验证、观测、漂移、变更集、克隆与下线；应用顺序在 `ssl`/`upstream` 之前，删除按逆序最后执行。
- **校验**：保存与编译期用 `metadata_schema` + `JsonSchemaLite` 校验（字段级错误）；发布时由 APISIX `PUT` 兜底。**预检不得调用 `POST /schema/validate/plugin_metadata`**：APISIX 3.21 该端点返回 500，预检需跳过此 kind。
- **观测口径**：APISIX 读回会补 `id`、`create_time`/`update_time`；观测与漂移剔除这些字段，避免与草稿产生永久差异。元数据不含 `encrypt_fields`，不进入密钥管线；将来出现密钥字段再按插件密钥方案扩展。
- **界面**：全局插件页新增「插件元数据」页签，schema 驱动表单 + JSON 切换；写操作要求 `gateway.write` 与 Mfa step-up，保存/删除写审计。视觉沿用 `DESIGN.md`，实现前走 `impeccable` 产出页面方向契约。
- **能力矩阵**：27 个带元数据插件从“部分支持（缺元数据）”改为按实际支持方式登记；`chaitin-waf` 在 M7 前仍受外部 WAF 服务可用性限制。

## 考虑过的替代方案

- **暂不托管（初版评估结论）**：元数据只影响全局默认，推迟到 M4（Prometheus 标签裁剪）或 M7（WAF）。负责人否决，选择现在补齐能力面。
- **只托管 3 个类型化插件（cors / limit-count / prometheus）**：成本仍是全链路，却产生“哪些插件可托管”的不一致规则。否决。
- **原始 JSON 逃生口**：绕过 schema 校验与对账，与“不做原始 APISIX JSON 编辑”的产品边界冲突。否决。

## 后果

- 27 个插件的元数据项可用；`chaitin-waf`、logger 全局格式/队列、限流响应头、CORS 引用表不再标“部分支持”。
- 快照新增一种资源 kind，发布步骤与漂移报告按插件名记录；回滚按历史快照恢复元数据。
- M2.6 产生一次数据库迁移（`plugin_metadata` 表与 `plugin_catalog.metadata_schema` 列），M3 紧随其后。
