# Design System: Cardo（枢）

> 2026-12-06：Phase 6 已将视觉方向替换为**瑞士信号（Swiss Interlocking，日间默认）+ 精密海图（Nautical Charting，夜间）**双极系统。
> 页面级落地细节以 [docs/Phase6-页面细节设计规范.md](docs/Phase6-页面细节设计规范.md) 为准；运行时令牌来源为 `web/src/shared/theme/tokens.css`。旧「Monochrome Hinge / 聚焦操作」实现只作迁移对照。
>
> 2026-12-06 视觉基线放宽（重构第 1 阶段）：为提升信息层次与可读性，后续版本允许在下列范围内超出「零阴影纯线框」的旧限制——卡片可使用低强度柔和投影（模糊 ≤ 12px、透明度 ≤ 8%）区分层级；允许使用图标插画、矢量插图与轻量纹理；允许引入交互式拓扑图、多维图表与实时大屏等富可视化组件。基础令牌、字号、间距与对比度要求不变，新增样式仍须走 `--c-*` 令牌，不引入字面色值（数据可视化例外见 Named Rules）。
>
> 2026-12-07 深度打磨（第 2 阶段，已验收）：确立**内容板（plate）**体系与**动效语法**。画布（`--c-canvas` + `.chart-canvas` 经纬网格）只承托内容，所有摘要、表格、清单、分区、空态、元信息都是一块落在画布上的板；板内不再叠板。动效收敛为「反馈与状态即时反馈 + 极少量一次性进场」，并新增两条经负责人确认的例外：卡片网格轻交错（`.m-stagger`，总时长 ≤ 200ms）与昼夜**圆形揭示**（View Transitions，`withThemeReveal`）。路由切换仍为 0ms。

## Overview

Cardo 是单组织基础设施纳管平台的操作台。日间像一张高对比的瑞士信号图：冷白工作面、炭黑品牌轨、信号蓝主操作、1px 刚性网格。夜间像一张精密海图：深海子午线底色、航标青高亮、低眩光、同样的几何与密度。两套主题共享同一套 `--c-*` 令牌、壳层与组件，不改变信息架构。

**关键特征**

- 画布 + 内容板：画布是带 1px 经纬网格的工作面，内容落在白色板上；板 = 1px 边 + 面板圆角 + 表面色 + 轻投影（`--c-shadow-card` + `--c-edge-light`），板内不再叠板。
- 页面标题 18px，控件 32px，表格行 44px，窄轨 68px，二级导航 200px，顶栏 56px。
- 主操作唯一；状态 = 6px 圆点 + 文字 + 低饱和底色 + 1px 同色细框。
- 数字、IP、端口、ID、版本、时间戳使用等宽/tabular。
- 全白 Logo 只出现在深色承载面（一级窄轨、门户品牌帽、初始化品牌区）。
- 中英双语同源，默认简体中文。

## Colors

### Day — Swiss Interlocking

- **Canvas** `#F5F7FA`：页面底色。
- **Surface** `#FFFFFF`：顶栏、表格卡片、任务卡片。
- **Surface subtle** `#F0F3F7`：表头、只读槽、输入底。
- **Surface hover** `#EBF0F5`：行悬停。
- **Border** `#D2D8E0`；**subtle** `#E3E8EE`；**strong** `#8C97A6`。
- **Ink** `#0F141C`；**secondary** `#364152`；**muted** `#5B6777`。
- **Accent** `#0969DA`；hover `#0550AE`；on-accent `#FFFFFF`。
- **Status**：成功 `#1A7F37` / `#E6F7ED`；警告 `#D29922` / `#FFF8DB`；错误 `#CF222E` / `#FFEBE9`；信息 `#0969DA` / `#E8F3FF`。
- **Rail** 始终深色 `#11151C`；active `#232B38`；indicator `#38BDF8`。

### Night — Nautical Charting

- **Canvas** `#09101C`；**Surface** `#0F1A2B`；**subtle** `#152338`；**hover** `#192A42`。
- **Border** `#1E3252`；**subtle** `#16263E`；**strong** `#32507D`。
- **Ink** `#E6F0FA`；**secondary** `#B8C9DE`；**muted** `#7C94B5`。
- **Accent** `#38BDF8`；hover `#7DD3FC`；on-accent `#05101C`。
- **Rail** `#060B13`；active `#112036`；indicator `#38BDF8`。

### Named Rules

- **The Surface-Not-Shadow Rule**：层级优先用三级表面与 1px 线表达；卡片允许极轻的柔和投影辅助分层（模糊 ≤ 12px、透明度 ≤ 8%），不得用大面积模糊或高对比阴影堆叠层级。实时状态点的同色 4px 脉冲与主按钮微高光继续保留。
- **The Plate Rule**：画布上的一切内容块都是板（摘要、表格、清单、分区、空态、元信息），板与板之间 16px；板内内容不再套第二层板壳，只用发丝分隔线与表面色区分；列表行在有可操作项时才整行点亮。
- **The One-Primary Rule**：每个页面只有一个 accent 填充主操作；其余为 secondary/quiet。
- **The Shape-Not-Color Rule**：状态必须同时有文字与形状/圆点，不能只靠颜色。
- **The Data-Exception Rule**：实时大屏的数据飞线（`#00E5FF` 正常 / `#FF3B30` 拦截）、终端视口、二维码和遮罩层允许字面颜色；其余 UI 必须使用 `--c-*`。

## Typography

**Family:** Geist Variable（本地打包，OFL-1.1）；中文回退 PingFang SC / Microsoft YaHei UI / Noto Sans CJK SC。

| 角色 | 字号 | 字重 | 用途 |
|---|---|---|---|
| 窄轨标签/表头/徽章 | 11px | 500/600 | 导航、表头、状态 |
| 辅助/说明 | 12px | 400/500 | 标签、hint、元数据 |
| 表格正文/副标题 | 13px | 400 | 单元格、页面副标题 |
| 标准正文/输入 | 14px | 400 | 表单、正文 |
| 分区/模态标题 | 16px | 600 | section、modal |
| 页面标题 | 18px | 600 | WorkspaceHeading |
| KPI 读数 | 22px | 600 | 摘要条 |
| 门户任务标题 | 24px | 600 | 登录/同意/设备 |

- 不使用流体 `clamp()`；中文标题负字距归零。
- ID、IP、端口、版本、时间戳使用 `--c-font-mono`；计数使用 tabular。

## Layout

- 壳层：`68px | 200px | minmax(0,1fr)`；二级导航仅多页面模块出现；`≤1024px` 收为模块菜单，`≤900px` 合并进抽屉。
- 顶栏 56px；内容内边距 24/32，最大宽 1600px；页面级不横向滚动。
- 垂直节奏（板制）：顶栏→页头 24，页头→首板 24，板与板 16，板内标题→内容 16，工具栏→表格 12，摘要→工具栏 16。
- 索引页：标题/副标题、4 格摘要、工具栏、表格板、分页。
- 详情页：返回、标题/状态、页签、内容板分区、粘性底部操作（长表单）；元信息直接落在画布时自成一块板。
- 门户：64px 深色品牌帽，420–480px 任务卡片，字段 44px，无管理导航；账户中心沿用同一套内容板。

## Components

- **Button**：32px / 28px；2px 圆角；13px/600；primary accent 填充 + 微高光 + 中性 1px 压边；secondary surface + 边；quiet 文字；danger 透明底 + 错误色文字（hover 才浮出错误色描边与底色，随后必进确认框）；add 虚线整行（“往下再加一条”）。
- **Input/Select/Textarea**：32px；2px 圆角；surface 底 + 1px 边；focus accent 双环；错误 err 边框 + 12px 文本；多行输入用 `f-control--multiline` + `f-control--code`。
- **Tabs**：40px；13px/600；2px accent 下划线由一条共享指示器滑动（`useSlidingIndicator`），计数 11px mono。
- **Table**：表头 36px（surface subtle，11px/600）、行 44px；1px subtle 分隔；悬停 surface-hover；选中 accent-subtle + 2px 左线；行内动作最多 2 个文本动作。
- **Summary**：一体式网格，1px 分隔；22px mono 读数；数值变化时数字滚动到位并闪一次墨色（`CountUp`），悬停顶部 2px 刻度线。
- **List**：落在画布上的板，行高 44px；板内清单只留发丝分隔线；行内无操作项时不做悬停高亮。
- **StatusBadge**：6px 圆点 + 文字 + 底色 + 细框。
- **Modal**：6px 圆角；560/720/960 宽；180ms 淡入 + 6px 上移；焦点陷阱。
- **Toast**：360px，右下；150ms；4s（有动作 6s）；支持一个文字动作，带独立关闭按钮。
- **Charts**：ECharts，1px 网格、11px 轴标签、日/夜主题；不做入场动画。
- **CodeMirror**：4px 圆角、32px 工具条、日/夜语法。
- **xterm**：固定深色视口；日间用强边框嵌入，夜间用弱边框。

## Motion

主题：**道岔 · 信号灯 · 枢 · 进出站**——动效只做三件事：把状态变化说清楚、把位移交代清楚、让新内容“到场”。页面之间不演。

| 场景 | 时长 | 说明 |
|---|---|---|
| 颜色/背景/边框 | 150ms | `cubic-bezier(.16,1,.3,1)` |
| 主按钮按压 | 80ms | translateY(.5px) |
| 表格行 | 100ms | 不位移 |
| 页签 / 二级导航 / 语言切换 | 150–220ms | 一条共享指示器滑动（transform + width） |
| 模态/抽屉/Toast | 180/200/150ms | 只做状态过渡；Toast 关闭时留一帧出站残影 |
| 骨架 → 内容 | 160ms | 淡入一次（`m-enter`） |
| 卡片网格交错 | 总时长 ≤200ms | `.m-stagger` + `--m-i`，每张间隔 24ms；只用于首屏卡片网格 |
| 摘要读数 | 400ms 计数 + 一次墨色闪烁 | `CountUp` + `m-flash-ink` |
| 向导步骤 | 150ms | 仅淡入，不横滑 |
| 昼夜切换 | 420ms | 从触发点圆形揭示（View Transitions，`withThemeReveal`） |
| 页面切换 | 0ms | 禁止淡入淡出/缩放/位移 |

- 不做滚动触发动画、不做逐行表格入场；列表交错只用于卡片网格（应用商店、概览态势卡），总量不超过 200ms。
- 进场只发生在「骨架/空白 → 真实内容」与层级切换（模态、抽屉、向导步骤）时，重复操作不再播。
- `prefers-reduced-motion: reduce` 时所有过渡/动画归零（`global.css` 统一），昼夜揭示即时切换，出站残影不渲染。
- 两条经负责人确认的规范例外：卡片网格交错、昼夜圆形揭示。它们各自隔离在 `.m-stagger` / `withThemeReveal` 中，如需回退只动这两处。

## Accessibility

- WCAG 2.1 AA；跳过链接、landmark、唯一 h1。
- 键盘全可用；模态/抽屉焦点陷阱；`Esc` 关闭；焦点归还。
- 表格 caption/th scope/aria-sort；表单 label/error/aria-invalid；Toast live region。
- 状态不只靠颜色；日/夜对比度均 ≥4.5:1（大字 ≥3:1）。
- `≤900px` 主控件 ≥44px；页面级无横向滚动。

## Implementation Map

- 令牌：`web/src/shared/theme/tokens.css`
- 主题切换：`web/src/shared/theme/theme.ts`；入口 HTML 内联首屏脚本
- 壳层：`web/src/panel/components/shell/`；路由元数据 `web/src/panel/routing.ts`
- 共享组件：`web/src/shared/components/ui/`、`layout/`、`focus/`
- 页面：`web/src/panel/pages/`；门户：`web/src/portal/pages/`
- 页面规范与验收：[docs/Phase6-页面细节设计规范.md](docs/Phase6-页面细节设计规范.md)
