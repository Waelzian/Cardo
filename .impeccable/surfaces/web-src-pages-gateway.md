---
version: 1
slug: "web-src-pages-gateway"
primary_target: "web/src/panel/pages/gateway"
related_targets: ["web/src/panel/components/shell/DeploymentScopeSelect.tsx", "web/src/panel/pages/gateway/registry/RegistryPage.tsx", "web/src/panel/pages/gateway/environments/EnvironmentsPage.tsx", "web/src/panel/pages/gateway/drift/DriftPage.tsx"]
---
> 2026-12-06 方向已替换：Phase 6 采用「瑞士信号（日间默认）+ 精密海图（夜间）」，本文件仅作迁移对照；现行页面规范见 [docs/Phase6-页面细节设计规范.md](../../docs/Phase6-页面细节设计规范.md)。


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

## Registry extension（2026-12-05）

新增 `/gateway/registry` 跨环境注册表，是定位与核对面，不是第二套操作台：顶部四格摘要、单行环境/类型/健康筛选、密排表格；类型只用文字标签，不新增颜色语义；能力用文字矩阵（允许 / 仅报告 / 运营方管理 / 未开启），外部网关注销、插件、证书与收敛的禁用态用一句说明替代可点按钮；详情沿用 `WorkspaceHeading` + `WorkspaceSection`，主操作是“修改注册信息”，其余动作回到实例页。空、错误、加载与窄屏都保留筛选和当前上下文；返回列表恢复滚动位置与焦点。跨环境页隐藏顶部环境/实例选择器，筛选属于页面自身。
