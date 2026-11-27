---
version: 1
slug: "web-src-pages-identity-userspage-tsx"
primary_target: "web/src/pages/identity/UsersPage.tsx"
related_targets: ["web/src/pages/overview/OverviewPage.tsx","web/src/pages/auth/LoginPage.tsx"]
---

# Surface brief — M1-B control panel

> **2026-11-27**：视觉方向将在 M2.8 全站 UI 重构中替换；本契约描述现任实现，待新方向确认后重写，不作为新页面的方向依据。见 [docs/UI重构方案.md](../../docs/UI重构方案.md)。

## Scope

Operate. The control panel shell, global overview, identity admin pages (users, groups, roles, clients, resources, scopes, signing keys, settings), and the user portal (login, account selection, consent, device activation, account self-service). Delivered in M1-B; gateway, server, and audit pages arrive in later milestones.

## Audience and job

Platform/IT administrators and developers share the panel. The administrator keeps identities, access, and configuration correct; the developer traces an OIDC client to its resource, scopes, and consent without leaving the record. Both work in long desktop sessions and need dense, predictable tables, keyboard reach, and visible state.

## Action and proof

The first surface is the Users index: scan the directory, filter by status/group/role, select a user, and read identity, state, and cross-references in one place. The memorable moment is the hinge: the selected record pivots into a detail leaf along the rail-edge hairline, carrying its identity and its "see also" references. Synthetic demo data is labelled as such; no invented customers, prices, or performance claims.

## Constraints

Bilingual Chinese/English, Simplified Chinese default. WCAG 2.1 AA. Desktop-first, responsive down to tablet. Monochrome dark surface; no chromatic accents, neon, glass, pure black, or decorative gradients. Layout follows Cloudflare Dashboard information architecture: grouped collapsible rail, top bar, page header, summary strip, tabs, table card, right detail leaf. The supplied logo lives in `web/public/brand` and is rendered all-white; the C+pin is also the interface pivot.

## Direction contract

THESIS: Cardo is the hinge between identity, traffic, and servers; the screen is a black-and-white precision instrument, not an ops-dashboard costume.

OWN-WORLD: Neutral near-black ground `#0A0B0D`, panel `#14161A`, raised surface `#101216`, ink `#F4F5F7`, neutral gray hierarchy, white primary actions. No chromatic accents; state is carried by shape and label. Swiss grotesk for UI and tabular numerals; the supplied logo is all-white, with Noto Serif SC only inside the logo for 枢.

STORY: The administrator sees the record, its state, and its cross-references in one leaf; the developer can copy an ID and trace a client to its scopes without leaving the page.

FIRST VIEWPORT: Grouped collapsible rail with the C+pin pivot on the active module; top bar with breadcrumb, search, language toggle, account; page header 用户 with invite action; a four-cell summary strip; status tabs; a table card with toolbar, dense index, and a right-hand record leaf with the C+pin hinge.

FORM: The Monochrome Hinge; seed: none (pinned) — “不要青铜，走黑白简约风格”、“我比较喜欢 Cloudflare Dashboard 的布局设计”。

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance.

## Unresolved

- Whether a light theme is required later; tokens are structured for it but only the dark theme ships in M1-B.
- Passkey ceremonies need a real authenticator for final visual/success verification.
- Responsive breakpoints (1180/1024/900) are implemented in CSS; only the 1280×720 desktop viewport was captured during M1-B acceptance.
