---
version: 1
slug: "web-src-pages-apps"
primary_target: "web/src/panel/pages/apps"
related_targets: ["web/src/panel/components/shell/Rail.tsx", "web/src/panel/App.tsx", "web/src/panel/pages/servers/ServerDetailPage.tsx"]
---
> 2026-12-06 方向已替换：Phase 6 采用「瑞士信号（日间默认）+ 精密海图（夜间）」，本文件仅作迁移对照；现行页面规范见 [docs/Phase6-页面细节设计规范.md](../../docs/Phase6-页面细节设计规范.md)。


# Phase 4 方向契约 — 应用商店与应用部署

> 沿用「聚焦操作」设计系统（`docs/UI重构方案.md`）与现有网关/节点页面模板；功能范围见 `docs/平台架构.md` §7 与 Phase 4 契约。

## 范围与任务

Operate。平台管理员与开发者浏览应用包、选择版本并部署到单台 Linux 节点；系统应用的生命周期动作需要另一名审批人确认。管理员在部署详情核对目标修订、已应用修订、操作步骤与实际容器状态，并执行升级、改配置、回滚、启停、检查与卸载。

## Direction contract

THESIS: 目录只负责定位和版本选择，部署向导一次只做一个决定，部署详情只负责核对与操作；不把目录、向导、审批和容器状态挤进一个弹窗或常驻侧栏。

OWN-WORLD: 连续深色工作面（`#131923`）、1px 发丝分区（`#3D4B5C`）；薄荷色（`#70E0CD`）只用于焦点、当前步骤、当前页签与主操作。系统/普通、状态/健康、操作状态都有文字徽章；slug、版本、修订号、端口、容器 ID 使用等宽字体；危险操作使用文字确认。

STORY: 管理员从 `/apps` 看到三层摘要与密排应用表，打开包详情核对版本与 manifest；点“部署此应用”进入四步向导，依次选版本、填参数与密钥、选节点与 host 端口、核对后创建。系统应用生成待审批操作，审批人在部署详情的操作页签批准或拒绝。部署详情持续轮询，展示目标/已应用修订、操作步骤、最近检查与容器状态；升级、改配置、回滚、启停、检查与卸载都在当前部署上下文内完成，返回列表保留筛选与页码。

FIRST VIEWPORT: 目录页是页头 + 三格发丝摘要（应用包/系统应用/运行部署）+ 单行搜索/来源筛选 + 语义表格；包详情页先给名称、slug、来源、类型、部署数与版本表，manifest 在下方可滚动。向导页首屏保留返回路径、应用名与四步进度，只渲染当前步骤表单。部署详情首屏保留返回、部署名、应用/节点、状态/健康徽章与操作条，下面是概览/修订/操作/容器页签；390px 不横向溢出，主控件 ≥44px。

FORM: 聚焦操作（`docs/UI重构方案.md`）。

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance.
