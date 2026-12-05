---
version: 1
slug: "realtime-map"
primary_target: "web/src/panel/pages/realtime"
related_targets: ["web/src/panel/App.tsx", "web/src/panel/components/shell/Rail.tsx", "web/src/panel/components/shell/AppShell.tsx", "src/Cardo.Observability/RealtimeMap"]
---
> 2026-12-06 方向已替换：Phase 6 采用「瑞士信号（日间默认）+ 精密海图（夜间）」，本文件仅作迁移对照；现行页面规范见 [docs/Phase6-页面细节设计规范.md](../../docs/Phase6-页面细节设计规范.md)。


# 方向契约 — 实时请求大屏

> 2026-12-05 确认。功能范围见 [实时请求大屏任务书](../../docs/cardo实时请求大屏.md)；视觉系统沿用 [聚焦操作](../../docs/UI重构方案.md)。本页是 Operate（运维人员盯屏并处置），不是品牌页。

## 范围与任务

平台/网关运维打开大屏，判断当前流量是否正常、攻击从哪里来、是否需要立刻拉黑某个来源。页面同时承担“盯屏”（全球/中国飞线、QPS/拦截率）和“处置”（右侧拦截卡片、写入网关黑名单）两件事；不承担历史回放与精确计费，历史证据仍去安全审计中心。

## Direction contract

THESIS: 一屏同时回答“现在有没有事”和“从哪来、要不要拦”。地图是主证据，右侧是待处置队列；不把地图缩成小卡片，也不把拦截列表塞进地图弹层。

OWN-WORLD: 沿用「聚焦操作」的连续深色工作面（`--f-bg #131923`）与发丝分区（`--f-line #3D4B5C`）；壳层、按钮、标签、焦点全部使用 `--f-*` 令牌与既有组件。数据层是本页唯一例外：正常流量用任务书指定的青蓝 `#00E5FF`，拦截流量用警示红 `#FF3B30`；两种颜色只出现在飞线、脉冲、图例和对应数值上，不进入按钮、导航或警告条。状态同时用文字/形状表达，不靠颜色单独承载。

STORY: 运维扫一眼顶部 QPS 与拦截占比，判断是否异常；在地图上看到攻击来源聚集在哪些地区；在右侧按时间看到最近的拦截卡片（地名、IP、原因、路径），点击把该 IP 加入目标网关的全局黑名单；保存后页面明确提示“发布后生效”，不假装已经阻断。

FIRST VIEWPORT: 顶部保留模块面包屑、页面标题、全球/中国分段切换、连接状态与采样徽标；其下是一条四格摘要（总 QPS、拦截 QPS、拦截占比、活跃来源）。主体是左侧自适应地图与右侧 320–360px 拦截情报列；地图占满剩余高度，不出现页面级横向滚动。390px 时地图在上、情报列在下，摘要折成两列。

FORM: 任务书指定「全球/中国双视图 + 飞线 + 右侧实时情报流」；在这套既定形态内做操作密度与可读性，不发明新的可视化隐喻。配色由任务书钉死（`#00E5FF` / `#FF3B30`），是数据层例外，不改全局设计系统。

SEED REFERENCE: seed: none (pinned) — 「正常业务流量：青蓝色（#00E5FF）流光飞线…安全拦截流量：警示红（#FF3B30）脉冲涟漪 + 高亮告警飞线」；「双视图切换」「侧边实时情报流」。

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance.
