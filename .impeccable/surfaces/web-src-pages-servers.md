---
version: 1
slug: "web-src-pages-servers"
primary_target: "web/src/pages/servers"
related_targets: ["web/src/components/shell/Rail.tsx", "web/src/pages/overview/OverviewPage.tsx"]
---
> 2026-12-06 方向已替换：Phase 6 采用「瑞士信号（日间默认）+ 精密海图（夜间）」，本文件仅作迁移对照；现行页面规范见 [docs/Phase6-页面细节设计规范.md](../../docs/Phase6-页面细节设计规范.md)。


# M3 方向契约 — 服务器

> 沿用「聚焦操作」设计系统（`docs/UI重构方案.md`）；功能范围见 `docs/平台架构.md` §7 与 `docs/M3-设计.md`。

## 范围与任务

Operate。平台/IT 管理员与开发者查看服务器在线状态、系统规格与实时指标，管理服务与容器（含尾部日志与白名单动作审批），在受控根目录下浏览/传输文件，经 MFA 再认证后打开录制型 Web 终端，并在事后回放终端录制与核对证书/只读安全策略。

## Direction contract

THESIS: 列表页负责快速定位节点与待审批事项；单台服务器进入全宽聚焦工作区，通过 6 个页签分别处理指标、服务/容器、文件、实时终端、命令/回放与代理安全，不把高密度表格与终端画布挤在同一视图。

OWN-WORLD: 连续深色工作面（`#131923`）、1px 发丝分区（`#3D4B5C`），薄荷色（`#70E0CD`）只用于焦点、当前页签与主操作；在线/离线/只读/待审批/录制中均有明确文字与语义徽章，路径/序列号/终端使用等宽字体。

STORY: 管理员打开 `/servers` 即可看到四格摘要与节点表；注册后复制一次性入网命令，节点上线即自动刷新 specs 与心跳；进入某台服务器后在 6 个页签间切换保留服务器上下文与返回列表入口；高危动作、终端、删文件、删除服务器与清理命令/传输/终端录制均触发既有 `StepUpDialog` 再认证，删除服务器后在线代理立即下线，终端顶栏持续提示「正在录制」。

FIRST VIEWPORT: 索引页展示页头、四格发丝摘要条（总台数/在线/离线/待审批）、工具栏与语义表格；详情页首屏保留面包屑、主机名、在线状态、只读标签、返回入口与 6 页签导航，窄屏（390px）不横向溢出且触控目标 ≥44px。

FORM: 聚焦操作（`docs/UI重构方案.md`）。

FINISH: 交付前运行 `npm run build`（含 `tsc`）与 `impeccable detect --json web/src/pages/servers`，并在本地容器演示环境中验证桌面与窄屏。
