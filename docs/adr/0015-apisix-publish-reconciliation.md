# APISIX 发布采用资源级 apply、对账与补偿回滚

> 状态：accepted（2026-11-21）。取代阶段 5“不可变快照 + pointer 原子切换”的发布承诺。
> 2026-11-22 修正：APISIX 3.21 不存在 `/apisix/admin/configs/validate`；实际预检端点为 `POST /apisix/admin/schema/validate/{resource}`，请求体即资源本身。M2 按实际端点实施。
> 2026-11-22 注：跨部署 `partially_applied` 已由 ADR-0022/0025 取消；M2.5 起发布来源增加 `acme` 与 `credential_sync`（见 ADR-0025）。

APISIX Admin API 没有跨资源事务：每个请求只写一个 etcd key，route、upstream、plugin 的变更不能原子生效，失败也没有内置回滚。因此，控制面板不能把“发布要么全部生效、要么旧配置继续服务”原样搬到 APISIX 上。

决定：PostgreSQL 是不可变快照与发布记录的系统记录；发布按依赖顺序对 APISIX 做资源级 apply（稳定 ID + `PUT`），发布前用 `/configs/validate` 做 schema 预检并自行校验引用；每步记录 before/after，失败时按旧快照补偿回滚，随后由对账循环收敛。PostgreSQL 的 pointer 只表示“期望版本”，不代表 APISIX 已原子切换。第一版不承诺集群级原子；需要流量级原子的关键环境，后续用蓝绿 APISIX + LB/DNS 切换实现。

**etcd 生命周期不归控制面板**：只通过 APISIX Admin API 管理配置与健康，不直连 etcd、不写 etcd、不提供 etcd 成员管理/备份恢复/defrag/升级按钮。etcd 端点与 TLS 属于 APISIX 部署配置，由外部预置或部署模板填写。

## 考虑过的替代方案

- **etcd 事务**：能保证存储原子提交，但绕过 Admin API 的校验、默认值、加密与引用检查，受 128 操作 / 1.5 MiB 限制，且数据面仍逐 key 异步应用。被否决。
- **standalone 全量替换**：单实例可做到整份替换，多实例仍会部分成功；官方定位为 Ingress/ADC 场景并标为实验性。被否决作为主发布通道。
- **蓝绿 APISIX**：唯一可靠的流量级原子切换，但双倍资源、证书与状态管理。保留为关键环境的后续选项。
- **直接写 etcd**：与 APISIX 内部 schema/加密强耦合，升级即返工。被否决。

## 后果

- 发布状态需要 `applying / partially_applied / converged / rolled_back / inconsistent` 等中间态，控制台不能只显示 `applied`。
- 需要集群单写者租约、发布步骤表、运行时读回、漂移报告与对账任务。
- 阶段 5 的“原子发布”表述与验收假设作废，按本 ADR 重写。
