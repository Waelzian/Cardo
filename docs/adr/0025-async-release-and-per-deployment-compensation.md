# 网关发布异步执行，以运行时为 diff 基准并补偿失败步骤

> 状态：accepted（2026-11-22，按“每部署一份配置”修订）。M2 实施。

## 背景

一次发布包含全量预检、资源 apply、读回验证与 `route_policies` 切换，可能超过前端 20 秒超时。APISIX 的资源级 apply 不是集群级原子操作，失败时必须让该部署恢复旧配置。发布后的对账还需要一个明确的“期望值”来源。配置以部署为单位（ADR-0022），发布不再跨部署 fan-out。

## 决定

- **异步执行**：`POST` 创建 `queued` 发布并返回 202 + `releaseId`，Hosted Service 执行；界面轮询发布详情。进程重启时残留的 `applying` 标记为 `inconsistent`，不自动续跑。
- **预检阻断**：开始 apply 前对部署做连通性、Admin/Viewer key、插件清单与 schema 校验；不通过即 `blocked`，不写任何资源。
- **按步骤补偿**：apply 失败时按捕获的 before 体逆序补偿已执行步骤；补偿成功发布 `rolled_back`，补偿失败 `inconsistent`。没有跨部署的 `partially_applied`。
- **策略切换**：该部署 `converged` 后，在本地事务里按 `deployment_id` 替换该部署的 `route_policies` 行；失败/回滚期间保持旧策略。
- **diff 基准**：apply 前用 Viewer key 读取该部署当前受管资源，按 observed 计算新增/更新/删除并捕获 before 体；读取失败算预检失败；与 observed 完全一致返回 `409 no_changes`，不写发布记录。
- **对账基准**：期望值是该部署的目标发布快照，不是草稿；默认只告警，人工确认后 reconcile 才重新 apply。

## 考虑过的替代方案

- **同步发布**：实现简单，但浏览器/代理超时会把成功发布显示成失败，也无法展示中间态。否决。
- **跨部署 fan-out + 部分生效**：需要“环境/逻辑网关”抽象与 `partially_applied` 状态；配置分叉时难以表达。否决。
- **以最后一次发布快照为 diff 基准**：不读运行时，无法发现外部修改与孤儿资源，补偿的 before 体也不准确。否决。
- **自动 reconcile**：会掩盖外部变更与事故原因。否决。

## 后果

- 发布与对账都需要 Viewer key；部署创建时必须同时提供 Admin 与 Viewer 两把 key。
- 每个部署独立发布、独立回滚、独立漂移；不存在“全部部署收敛”的全局状态。
- 发布记录、步骤与补偿结果成为主要追溯依据；审计事件同步写入，但不替代发布记录。
- 克隆生成的新路由 ID 让 `route_policies` 继续按 `route_id` 全局唯一，边缘契约不变。
