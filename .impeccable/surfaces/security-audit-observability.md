---
version: 1
slug: "security-audit-observability"
primary_target: "web/src/panel/pages/audit"
related_targets: ["web/src/panel/pages/gateway/observability", "web/src/panel/App.tsx", "web/src/panel/components/shell/Rail.tsx", "web/src/panel/components/shell/TopBar.tsx"]
---
> 2026-12-06 方向已替换：Phase 6 采用「瑞士信号（日间默认）+ 精密海图（夜间）」，本文件仅作迁移对照；现行页面规范见 [docs/Phase6-页面细节设计规范.md](../../docs/Phase6-页面细节设计规范.md)。


# Phase 5 方向契约 — 安全审计中心与网关观测

> 2026-12-05 确认「聚焦操作」。功能范围与规格见 [Phase 5 契约](../../docs/重构-Phase5-审计与可观测契约.md) 与 [UI 重构方案](../../docs/UI重构方案.md)。

## 范围与任务

Operate。管理员与审计员按来源查询控制面变更、身份登录与网关拒绝日志，判断覆盖范围并导出证据；网关运维查看健康、拒绝率、依赖错误、24 小时趋势与平台告警，必要时手动采集/评估。

## Direction contract

THESIS: 审计先定位再核对证据；观测先看健康与告警，再下钻趋势。两个页面都不把采样数据说成精确总数，也不把控制面/数据面混成一张表。

OWN-WORLD: 深色连续工作面、细线分区；薄荷色用于当前视图、焦点和主操作；结果/覆盖/告警级别用文字与形状，不只靠颜色。时间、ID 与数值使用等宽或 tabular。

STORY: 审计员在三个 Tab 间切换时保留各自筛选与游标；打开事件详情能看到统一字段与原始 JSON；网关日志明确标注“采样”。运维在观测页看到哪台网关需要关注，点击“查看审计”带着过滤条件回到审计中心。

FIRST VIEWPORT: 壳保留模块、面包屑；审计页首屏是标题、三 Tab、时间范围与过滤、密排表格；观测页首屏是六格摘要、网关健康表与 24 小时趋势。窄屏工具栏折行、表格在卡内横向滚动，页面不横向溢出。

FORM: 聚焦操作；三 Tab 各自独立游标；覆盖/来源/结果使用短枚举徽标；告警级别与状态成对出现。

FINISH: 未验收与未记录即未完成；交付时同步 Phase 5 契约、ADR-0049、`tools/refactor-phase5-accept.ps1` 与页面截图。
