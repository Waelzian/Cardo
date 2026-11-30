---
version: 1
slug: "web-src-pages-gateway"
primary_target: "web/src/pages/gateway"
related_targets: ["web/src/components/shell/DeploymentScopeSelect.tsx", "web/src/pages/gateway/routes/RoutesPage.tsx", "web/src/pages/gateway/releases/ReleasesPage.tsx"]
---

# M2.8 方向契约 — 网关

> 2026-11-29 确认「聚焦操作」。适用已交付网关页面和 M2.7 操作入口；功能范围与规格见 [UI 重构方案](../../docs/UI重构方案.md)。

## 范围与任务

Operate。管理员、开发者和应用负责人按部署管理接入规则、上游、证书、调用方、插件及已交付原生资源，核对并发布变更，同时处理失败、回滚和漂移。保留 `?env=&dep=`、现有状态、插件工作台、M2.7 入口、再认证与既有发布边界。

## Direction contract

THESIS: 列表负责定位，复杂工作区负责操作，核对负责说明影响；不把三件事都挤进固定详情栏，也不把草稿说成已生效。

OWN-WORLD: 深色连续面、细线分区；薄荷色用于焦点、当前视图和主操作，待发布／已生效／失败都有状态文字。路径用等宽字；文案使用已定网关术语。

STORY: 在既有发布流程里，管理员始终知道部署、对象、当前值、草稿与运行时结果。切回列表恢复筛选、分页、选中项和焦点；敏感操作的再认证不变。

FIRST VIEWPORT: 壳保留模块、面包屑和环境／部署。索引展示工具栏和密排语义表格；规则编辑以对象名领头，并排字段改为窄屏单列；核对页显示明确标注的当前值与发布后值。窄屏也不能丢上下文或操作。

FORM: 聚焦操作；第二轮对照，挑战者 digital-design-canon-metro-typographic-tiles；seed:8ca1f302828b3a6b。负责人选择「聚焦操作」。

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance.
