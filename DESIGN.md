---
name: Cardo（枢）
description: Monochrome control panel for identity, traffic, and servers.
colors:
  bg: "#0a0b0d"
  surface: "#14161a"
  surface-raised: "#101216"
  surface-hover: "#1a1d22"
  surface-active: "#20242a"
  line: "#262a31"
  line-strong: "#363b44"
  ink: "#f4f5f7"
  ink-secondary: "#a9aeb8"
  ink-tertiary: "#7f8590"
  state-active: "#dde0e5"
  state-pending: "#c3c8d0"
  state-disabled: "#8f959f"
  focus: "#ffffff"
typography:
  headline:
    fontFamily: "Geist Variable, PingFang SC, Microsoft YaHei, Noto Sans SC, sans-serif"
    fontSize: "26px"
    fontWeight: 600
    lineHeight: 1.1
    letterSpacing: "-0.03em"
  title:
    fontFamily: "Geist Variable, PingFang SC, Microsoft YaHei, Noto Sans SC, sans-serif"
    fontSize: "20px"
    fontWeight: 600
    lineHeight: 1.2
    letterSpacing: "-0.02em"
  body:
    fontFamily: "Geist Variable, PingFang SC, Microsoft YaHei, Noto Sans SC, sans-serif"
    fontSize: "12px"
    fontWeight: 400
    lineHeight: 1.45
  label:
    fontFamily: "Geist Variable, PingFang SC, Microsoft YaHei, Noto Sans SC, sans-serif"
    fontSize: "9.5px"
    fontWeight: 500
    lineHeight: 1.3
    letterSpacing: "0.1em"
  numeric:
    fontFamily: "Geist Variable, PingFang SC, Microsoft YaHei, Noto Sans SC, sans-serif"
    fontSize: "10.5px"
    fontWeight: 400
    lineHeight: 1.3
    fontFeature: "tnum"
rounded:
  xs: "2px"
  sm: "6px"
  md: "8px"
spacing:
  xs: "4px"
  sm: "8px"
  md: "12px"
  lg: "16px"
  xl: "20px"
  section: "32px"
components:
  button-primary:
    backgroundColor: "{colors.ink}"
    textColor: "{colors.bg}"
    rounded: "{rounded.sm}"
    padding: "0 13px"
    height: "34px"
  button-ghost:
    backgroundColor: "transparent"
    textColor: "{colors.ink-secondary}"
    rounded: "{rounded.sm}"
    padding: "0 13px"
    height: "34px"
  input:
    backgroundColor: "{colors.surface-raised}"
    textColor: "{colors.ink}"
    rounded: "{rounded.sm}"
    padding: "0 10px"
    height: "30px"
  card:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.ink}"
    rounded: "{rounded.md}"
  nav-item-active:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.ink}"
    rounded: "{rounded.sm}"
  tab-active:
    backgroundColor: "transparent"
    textColor: "{colors.ink}"
    height: "38px"
---

# Design System: Cardo（枢）

> **2026-11-27 方向重置**：负责人决定在 M2.8 全站 UI 重构中替换本视觉世界。本文件与 `.impeccable/surfaces/` 描述现任实现（The Monochrome Hinge），只作为迁移基线；新方向确认并构建完成后重写本文件。方向确认前不要按本文件新增页面或扩展组件。见 [docs/UI重构方案.md](docs/UI重构方案.md) 与 [ADR-0037](docs/adr/0037-full-ui-refactor-and-visual-reset.md)。

## Overview

**Creative North Star: "The Monochrome Hinge"**

Cardo is the hinge between identity, traffic, and servers. The interface is a black-and-white precision instrument: records sit in a dense index and pivot into a detail leaf along a single hairline hinge. Cloudflare Dashboard is the layout reference — grouped collapsible rail, top bar, page header, summary strip, tabs, table card, and a fixed right-hand detail leaf — not a palette reference. The surface is monochrome by decision: hierarchy is carried by value, weight, hairline geometry, and label, never by a chromatic accent.

The world enters through four things only: a neutral near-black palette, a Swiss workhorse grotesk with tabular numerals, high information density with 44px rows, and the C+pin pivot taken from the supplied Cardo logo. The layout stays a working product of its category; no page should read as an artifact of a poster or a terminal.

**Status (2026-11-22):** direction confirmed by the project owner; M1-B is delivered in `web/` (React + TypeScript + Vite). The control panel covers overview, users, groups, roles, clients, resources, scopes, signing keys, and settings; the portal covers login/MFA/passkey, account selection, consent, device activation, registration/invitation/email verification, and account self-service. M2-B adds the gateway group and the top-bar environment + deployment selector. M2.5-C extends the same index-plus-leaf workbench with certificates, consumers/consumer groups, global plugins, deployment-scoped plugin catalog and forms, certificate issuance settings, and the expanded route/upstream forms; the vocabulary stays monochrome and adds no new colour. **2026-11-25:** the plugin editor becomes a shelf-plus-stack workbench (drag or click to add, one open block, translated catalog); the route form gains a section rail inside a 1080px modal; the global-plugins page gains a "plugin metadata" tab — the same index-plus-leaf table with a schema-driven metadata editor in a modal. **2026-11-25 (polish):** the access-rule table compresses to five columns (name + application + access type, matching + methods, protection + binding, upstream, status) and becomes labeled cards under 720px; the toolbar wraps on mobile and its two selects name their scope; summary counts are explicitly page-scoped and the list gains error/retry and an empty-state creation action. The plugin shelf adds a 常用 / 全部 scope toggle with a twelve-plugin common drawer and boundary badges; the stack hides the value summary on narrow containers.

**Implementation map:** `web/src/theme/tokens.css` (tokens), `web/src/theme/layout.css` / `controls.css` / `leaf.css` / `gateway.css` / `plugins.css` (page, controls, leaf, gateway vocabulary, plugin workbench), `web/src/components/shell` (rail, top bar, deployment selector, shell), `web/src/components/brand` (logo lockup and C+pin pivot), `web/src/components/layout` (page header, summary strip, tabs, pagination, detail leaf), `web/src/components/ui` (status marks, modal, toast, OTP setup), `web/src/pages/identity` (admin surfaces and certificate issuers), `web/src/pages/gateway` (environments/applications/routes/upstreams/certificates/consumers/global-plugins/releases/drift, shared plugin workbench and `plugins/copy` catalog copy), `web/src/pages/account` (portal self-service), `web/src/pages/portal` (login, account selection, consent, device, registration), `web/src/pages/setup` (initialization wizard), `web/src/i18n` (bilingual dictionary + `gateway.ts`), `web/src/api` (typed API client).

**Key Characteristics:**
- Monochrome near-black surfaces, white primary actions, neutral gray hierarchy.
- Cloudflare-style information architecture: grouped collapsible rail, top bar, summary strip, tabs, table card, right detail leaf.
- 44px table rows, 36px sticky headers, 30px controls, 34px buttons.
- Hairline borders and tonal layering; one soft shadow on the detail leaf only.
- The supplied logo's C-bracket + pin is the pivot marker; no other brand mark is invented.
- Bilingual Chinese/English, Simplified Chinese default.
- Gateway pages add: environment/deployment selector, changeset diff list, release step log, plugin workbench (shelf + stack, drag or click to add, one open block), a plugin-metadata tab with a schema-driven modal editor, credential reveal-once dialog, and certificate material redaction. All remain monochrome; status is shape + label.

## Colors

A purely neutral palette. There is no accent hue; white is the action color, and gray value carries structure.

### Primary

- **Paper White** (#F4F5F7): primary action fill, active tab underline, selected-state pivot, primary text. It is the only filled white area on a page and is used sparingly.

### Neutral

- **Obsidian Ground** (#0A0B0D): page and rail background.
- **Graphite Panel** (#14161A): cards, summary strip, detail leaf, active navigation item.
- **Deep Graphite** (#101216): inputs, table header, control wells.
- **Hover Graphite** (#1A1D22): row and navigation hover.
- **Active Graphite** (#20242A): selected table row.
- **Hairline** (#262A31): default 1px borders and row rules.
- **Strong Hairline** (#363B44): secondary button borders, table tags, focus-adjacent edges.
- **Muted Silver** (#A9AEB8): secondary text, values, navigation labels.
- **Dim Silver** (#7F8590): captions, metadata, placeholders, footer.
- **Active Silver** (#DDE0E5): active state label.
- **Pending Silver** (#C3C8D0): pending state label.
- **Disabled Silver** (#8F959F): disabled state label.
- **Focus White** (#FFFFFF): focus ring only.

### Named Rules

**The No-Chroma Rule.** No chromatic accent appears anywhere in the product UI. Do not introduce blue, green, amber, red, bronze, or purple; state and hierarchy are carried by value, weight, shape, and label.

**The White-Action Rule.** The primary action is the only filled white surface on a page. Secondary actions are hairline outlines; never introduce a colored primary or a second filled action.

**The Shape-Not-Color Rule.** Active is a filled square, pending a hollow square, disabled a hollow square with a diagonal strike; every mark is accompanied by its label. Color is never the only carrier of state.

## Typography

**Display Font:** Geist Variable (with PingFang SC, Microsoft YaHei, Noto Sans SC fallbacks for Chinese)
**Body Font:** Geist Variable (same stack)
**Label / Numeric Font:** Geist Variable with `font-variant-numeric: tabular-nums`

**Character:** A neutral Swiss grotesk that stays quiet at 9.5px labels and dense 12px tables; the Chinese fallbacks keep the same weight and color. The only serif in the system is the `枢` inside the supplied logo — it is part of the mark, not a display face. The logo wordmark is supplied artwork, not a UI typeface; never substitute Geist for it or rebuild it from type.

### Hierarchy

- **Headline** (600, 26px/1.1, -0.03em): page title only, once per page.
- **Title** (600, 20px/1.2, -0.02em): detail-leaf name and the largest in-page emphasis.
- **Body** (400, 12px/1.45): table cells, form values, descriptions. Secondary copy at 11px, captions at 10.5px.
- **Label** (500, 9.5px/1.3, 0.1em, uppercase): table headers, summary labels, metadata labels, rail group names.
- **Numeric** (400, 10.5–20px, tabular): IDs, dates, counts, MFA ratios, pagination.

### Named Rules

**The Tabular Rule.** Every identifier, count, date, and numeric ratio uses tabular numerals; proportional figures in a table are a defect.

**The One Serif Rule.** No serif display type in the interface. The serif `枢` exists only inside the supplied logo artwork.

**The Label-Case Rule.** Labels are the only uppercase text; headings and body copy are sentence case in both languages.

## Layout

The shell is a two-column grid: a 248px rail and a fluid main column. At 1180px and below the rail collapses to 72px, keeping icons and the white C+pin pivot; the toggle sits at the rail foot. The top bar is 64px. Content padding is 24px top, 32px sides, 28px bottom.

The page template, top to bottom: page header (title + subtitle on the left, primary action on the right); a four-cell summary strip (1px separators, 8px radius); a tab row with a 2px active underline; then a body grid of `minmax(0, 1fr) 340px` with an 18px gap. The left column is a table card (toolbar + table + footer); the right column is the detail leaf. At 1024px and below the leaf stacks under the table; at 900px and below the table scrolls horizontally without collapsing columns.

Density is deliberate: 44px table rows, 36px sticky header, 30px inputs and selects, 34px buttons, 38px tabs, 13/16px summary padding. The table scrolls inside its card; the page itself does not grow beyond the viewport.

## Elevation & Depth

Flat by default. Depth is tonal: Obsidian Ground → Graphite Panel → Hover Graphite → Active Graphite, separated by 1px hairlines. The only shadow in the system belongs to the detail leaf, which lifts off the page as a second surface.

### Shadow Vocabulary

- **Leaf lift** (`box-shadow: 0 24px 60px rgb(0 0 0 / 42%), 0 2px 8px rgb(0 0 0 / 30%)`): the right-hand record leaf only.

### Named Rules

**The One Shadow Rule.** Only the detail leaf carries a shadow. Cards, summary strips, tables, buttons, and inputs are flat with hairlines; a shadow anywhere else is a defect.

**The No-Glow Rule.** No colored shadows, halos, blurs, or glass. Depth comes from value and one soft black shadow.

## Shapes

The corner language is 8px for cards, summary strips, and the detail leaf; 6px for buttons, inputs, selects, and navigation items; 2px for tags and small badges. Hairlines are always 1px. There are no pill-shaped cards and no fully round controls; the avatar and the status square are the only circular or square exceptions. The supplied logo's C-bracket, with its flat faces and rounded corners, is the reference for the 6–8px radius and the C+pin pivot.

## Components

### Buttons

**Character:** quiet, precise, and unmistakably secondary except for the one white primary.

- **Shape:** 6px radius, 34px height, 0 13px padding, 12px label.
- **Primary:** Paper White fill, Obsidian Ground text, 600 weight; hover becomes pure white.
- **Ghost:** transparent fill, Strong Hairline border, Muted Silver text; hover raises text to Paper White and border to Dim Silver.
- **Small:** 30px height, 0 10px padding, 11.5px label, used inside table toolbars.

### Inputs / Fields

- **Style:** 30px height, 6px radius, Deep Graphite fill, Hairline border, 10px horizontal padding, 12px text.
- **Focus:** 1px Focus White border; the browser outline is replaced by this border.
- **Placeholder:** Dim Silver; it must remain distinguishable from a value.
- **Selects:** native selects with `color-scheme: dark`; no custom popup.

### Tabs

- **Style:** 38px height, 12px label, 26px gap, 1px Hairline baseline.
- **Active:** 2px Paper White bottom border and Paper White text; count in Muted Silver.
- **Inactive:** Dim Silver; hover Muted Silver. Arrow keys move selection and focus.

### Summary Strip

- **Style:** four equal cells in one Graphite Panel rectangle, 8px radius, 1px Hairline separators.
- **Label:** 9.5px uppercase Dim Silver.
- **Value:** 20px tabular Paper White, 500 weight; ratios use a smaller Dim Silver denominator.
- No icons, no accent, no cards inside cards.

### Table

- **Header:** 36px sticky row, Deep Graphite fill, 9.5px uppercase Dim Silver labels, 1px Hairline bottom border.
- **Rows:** 44px, 1px Hairline rules, Muted Silver values, Paper White primary cell text. The access-rule table uses five columns and folds application + access type into the name subline.
- **Hover:** Hover Graphite; no zebra striping.
- **Selected:** Active Graphite with a 5px Paper White pivot dot before the accession number.
- **Status:** shaped marks with labels (see Status Marks).
- **Tags:** 2px radius, 1px Strong Hairline, 9.5px Muted Silver; no colored tags.
- **Toolbar:** 30px controls, search 240px, a right-aligned result count, and a ghost export button. Under 720px the toolbar wraps: search full width, the two selects half width each with their scope named in the first option, and the count on its own line.
- **Mobile table:** under 720px a table may switch to labeled record cards (as the access-rule table does) instead of horizontal scrolling; the row keeps its focus ring and selected fill.

### Detail Leaf

The signature component. A 340px Graphite Panel with an 8px radius, 1px Hairline, and the leaf-lift shadow. A 1px hinge line runs down its left edge; the supplied logo's 16px C+pin mark sits at the top of that line. The content order: record label (`档案 U-0184`), 20px name, email, status mark, a 2×2 meta grid, a `See also` list of 36px rows with monochrome dots and tabular counts, and a footer with the data source and timestamp. When the selected record changes, the leaf enters with a 180ms ease-out 8px pivot from the hinge (transform only); reduced motion renders it instantly.

### Status Marks

- **Active:** 6px filled Paper White square + Active Silver label.
- **Pending:** 6px hollow Paper White square + Pending Silver label.
- **Disabled:** 6px hollow Dim Silver square with a 1px diagonal strike + Disabled Silver label.
- The label is mandatory; shape is the secondary signal.

### Navigation

- **Rail:** 248px (72px collapsed), Obsidian Ground, 1px Hairline right border, 26px white logo lockup, 9.5px uppercase group labels (身份 / 平台), 34px items with 15px icons.
- **Hover:** Hover Graphite fill; active is Graphite Panel fill with Paper White text and a 12px C+pin mark on the rail-edge hairline.
- **Collapse:** a 26px square toggle at the rail foot; below 1180px the rail collapses automatically.
- **Top bar:** 64px, breadcrumb in 10.5px uppercase, a 300px search control, the Demo chip, a 中/EN segmented toggle, and a static account identity. No notification or help icons until they have real behavior.

### Deployment Scope Selector

The only gateway shell control. Two native selects (environment / deployment) in one 34px elevate well at the top bar's right side, separated by a hairline slash. It writes `?env=&dep=` and drives every gateway page. Below 900px the crumb hides, the selector takes the available width, the account name and its chevron hide, and the language toggle narrows to 28px per option. Never duplicate the scope as a page heading.

### Changeset and Release Log

- **Diff list:** 38px rows, kind tag, record name, and a monochrome change label prefixed `+` / `−` / `·`; no color. Added/removed/modified are text, never hue.
- **Release steps:** a compact ordered list in the leaf: sequence number, phase · action, resource kind and short ID, HTTP status and compensation result. Failure text is Disabled Silver; the row keeps the 1px hairline rhythm.
- **Release status:** shape + label, reusing the status mark vocabulary (`queued` hollow, `converged` filled, `rolled_back`/`blocked`/`inconsistent` struck hollow).

### Plugin Shelf and Stack

The plugin editor is a parts bin beside a stack of built blocks, not a checklist.

- **Shelf:** a 236px column with a search field, a two-option scope control (常用 / 全部), and drawers. 常用 is the default and lists twelve high-frequency plugins in one drawer (limit-count, limit-req, limit-conn, api-breaker, cors, ip-restriction, request-validation, proxy-rewrite, response-rewrite, proxy-cache, gzip, request-id); 全部 shows six category drawers (访问与安全 / 流量治理 / 改写与转换 / 日志与观测 / AI 网关 / 其他). Search always covers every plugin. Each drawer header is 32px with a `+`/`−` caret and a tabular count; each item is a two-line 36px row (translated title over the technical id) with a grip mark and a 24px `+` at the right. A small boundary badge may add a third line (`仅路由`, `需 API Key`, `会改写错误响应`, `需 Kafka 上游`, `需 WebSocket 上游`, `依赖外部服务`, `勿留生产`). Already-enabled items stay listed, muted, with a check instead of `+`. Context-blocked items live in a collapsed “当前不可用” drawer and state the reason inline.
- **Stack:** the right column. Its header names the position (“当前接入规则的插件”) and counts enabled blocks. An empty stack is a dashed drop zone: “从左侧拖入插件，或点击 + 添加”. Blocks are hairline-separated rows, never nested cards: a 44px header with a filled pivot square, translated title, technical id, a collapsed summary of up to two configured values, form/JSON toggle, and a remove button. The body is a Deep Graphite well with the hinge hairline on its left; only one block is open at a time.
- **Add/remove:** drag from the shelf or press `+`/Enter; after adding, focus moves to the new block header and a polite live region announces it. Removing focuses the next block, or the shelf search when the stack empties. Drag is an accelerator, never the only path.
- **Density:** fields sit on a two-column grid; booleans, enums, and numbers take one column, text/JSON/lists/maps take both. Conditional fields (e.g. `policy=redis`) collapse into an “高级字段” disclosure. Field labels are translated with the technical id in 9.5px monospace; APISIX schema notes fall back behind a small “上游” tag.
- **Ordering:** the stack groups by category and never claims execution order; a footer line states that APISIX plugin priority decides it.
- **Narrow workbench:** under a 720px container the shelf stacks above the stack with a 46% / min 300px shelf, its list becomes two columns, the grip hides (click remains the primary add path), the scope note stays one line, and the block header drops its value summary so the title, id, and badges fit.
- **Errors:** server-side field errors render under the field in 10.5px Paper White (`field-error`), replacing the hint; a plugin-level error becomes a hairline note at the top of the block body; JSON mode lists field errors under the textarea (five visible, the rest behind a disclosure) because a raw JSON blob cannot carry reliable line markers.
- **Secrets:** a configured secret shows the `已配置` tag plus a ghost `清除` action; clearing swaps the tag for `将清除` with `取消清除`, removes the field on save, and is unavailable for required secrets. Leaving the field blank still means "keep".
- **JSON mode:** the label row carries a ghost `格式化` action, enabled only while the text parses; formatting never rewrites values.

### Logo

The supplied lockup is the only brand mark: C-bracket + pin, `Cardo`, and `枢` in one SVG. On the dark surface it renders all-white; the C+pin is reused as the rail and leaf pivot. Source copies live in `web/public/brand/`; the components are `BrandLogo.tsx` (full and icon-only) and `PivotMark.tsx`. Minimum height is 24px; keep clear space equal to the pin width; never recolor the mark or rebuild it from type.

### Empty State

Centered in the table card: 14px Paper White title, 11.5px Dim Silver guidance, no illustration. The detail leaf shows a matching empty panel when no record matches.

## Do's and Don'ts

### Do:

- **Do** keep every surface monochrome; use Paper White as the only filled primary action.
- **Do** use the supplied C+pin mark as the pivot on the rail active item and the detail leaf.
- **Do** keep the Cloudflare-style page order: header → summary strip → tabs → table card + detail leaf.
- **Do** keep 44px table rows, 36px sticky headers, 30px controls, and 8px cards.
- **Do** set identifiers, dates, counts, and ratios in tabular numerals.
- **Do** pair every status shape with its text label.
- **Do** keep Chinese and English in one dictionary, Simplified Chinese by default.
- **Do** show a 1px Focus White ring with 2px offset on every keyboard focus.

### Don't:

- **Don't** use bronze, blue, green, amber, red, purple, or any chromatic accent — including for destructive actions; use a clear label and confirmation instead.
- **Don't** use neon, glass, blur, pure black (#000), gradient text, or decorative background gradients.
- **Don't** add colored `border-left` or `border-right` accents, colored shadows, or glow.
- **Don't** use serif display type outside the `枢` inside the supplied logo.
- **Don't** introduce floating metric cards, nested cards, pill-shaped containers, or emoji in place of icons.
- **Don't** add navigation items or toolbar icons that do not have real behavior.
- **Don't** change the logo's colors, proportions, or letterforms.
