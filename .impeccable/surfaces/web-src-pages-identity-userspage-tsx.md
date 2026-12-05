---
version: 1
slug: "web-src-pages-identity-userspage-tsx"
primary_target: "web/src/components/shell/AppShell.tsx"
related_targets: ["web/src/components/shell/Rail.tsx", "web/src/components/shell/TopBar.tsx", "web/src/pages/overview/OverviewPage.tsx"]
---
> 2026-12-06 方向已替换：Phase 6 采用「瑞士信号（日间默认）+ 精密海图（夜间）」，本文件仅作迁移对照；现行页面规范见 [docs/Phase6-页面细节设计规范.md](../../docs/Phase6-页面细节设计规范.md)。


# M2.8 方向契约 — 面板壳与概览

> 2026-11-29 确认「聚焦操作」。适用共享壳与概览；令牌和迁移规则见 [UI 重构方案](../../docs/UI重构方案.md)。

## 范围与任务

Operate。管理员和应用负责人从概览进入当前模块，在桌面端长时间操作，需要快速定位模块、作用域和对象；窄屏保留完整能力。概览只使用现有权限下可见的摘要和入口。不改导航分组、顺序、路由和权限。

## Direction contract

THESIS: 当前工作区优先；壳只负责定位、切换和返回，不将概览做成没有数据来源的卡片墙。

OWN-WORLD: 连续深色表面、细分隔和高对比文字。薄荷色定位当前项、焦点和主操作；不复用装饰性铰链，正式白色 Logo 原样保留。

STORY: 从模块进入任务、回到索引时认得同一个位置和筛选结果；切换部署或语言只改对应上下文，不改权限与信息结构。

FIRST VIEWPORT: 既有模块分组、面包屑、部署选择或用户搜索、语言与账号入口在壳内可定位；概览只展示现有摘要和有权进入的模块。窄屏收起导航，关闭后归还焦点。

FORM: 聚焦操作；第二轮对照，挑战者 digital-design-canon-metro-typographic-tiles；seed:8ca1f302828b3a6b。负责人选择「聚焦操作」，仅采纳平涂色面、字号层级及聚焦方式，不移植磁贴交互。

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance.
