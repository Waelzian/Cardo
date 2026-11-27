---
version: 1
slug: "m1b-identity-portal"
primary_target: "web/src/pages/identity"
related_targets: ["web/src/pages/portal/LoginPage.tsx","web/src/pages/account/AccountLayout.tsx","web/src/pages/setup/SetupPage.tsx"]
---

# Surface brief — M1-B identity admin and portal

> **2026-11-27**：视觉方向将在 M2.8 全站 UI 重构中替换；本契约描述现任实现，待新方向确认后重写，不作为新页面的方向依据。见 [docs/UI重构方案.md](../../docs/UI重构方案.md)。

## Scope

Operate and authenticate. The remaining M1-B identity admin surfaces (overview, groups, roles, clients, resources, scopes, signing keys, settings) and the user portal (login, MFA enrollment, account selection, consent, device activation, registration, invitation, email verification, account self-service, initialization wizard). Gateway, server, and audit pages arrive later; no dead navigation entries.

## Audience and job

Platform/IT administrators keep identities, OIDC clients, scopes, and policy correct in long desktop sessions. Developers trace a client to its resources and scopes without leaving the record. Portal users finish a short task — sign in, pick an account, approve an application, activate a device, manage their own credentials — with minimal reading and no unrelated organization data.

## Action and proof

Admin first action: scan the index, select a record, and act in the detail leaf. Portal first action: complete the one task on the page. Proof is state that reflects the backend: a rotated key shows one active and one retiring; a consent decision returns the registered callback with a code; a sensitive write either completes after step-up or explains why it cannot. Synthetic data is never presented as production data.

## Constraints

Bilingual Chinese/English, Simplified Chinese default. WCAG 2.1 AA. Desktop-first, responsive down to tablet (1180/1024/900 breakpoints). Monochrome dark surface; no chromatic accents, neon, glass, pure black, or decorative gradients. Cloudflare-style IA: grouped collapsible rail, top bar, page header, summary strip, tabs when a state dimension exists, table card and right detail leaf; portal pages use the centered card or the wide account layout. The supplied logo and C+pin pivot are the only brand marks. No control without real behavior.

## Direction contract

THESIS: Cardo is the hinge between identity, traffic, and servers; a record is read in the index and pivots into its leaf, and a portal task ends in a clean redirect or a visible state change.

OWN-WORLD: The same neutral near-black ground, graphite panels, hairline geometry, white primary action, and shape-plus-label status language as the Users first surface. Sensitive action confirmation is monochrome: a clear verb and a re-verification dialog, never a colored alert.

STORY: The administrator sees cause and effect in one place — a client's scopes, a role's permissions, a key's retirement, a policy's effect. The portal user sees only the current task and what it will grant.

FIRST VIEWPORT: Admin — page header, four-cell summary strip, optional tabs, toolbar, dense table, detail leaf with hinge and C+pin. Portal — brand, one panel, the task, one primary action, language toggle, no admin rail.

FORM: The Monochrome Hinge; seed: none (pinned) — "不要青铜，走黑白简约风格" and "我比较喜欢 Cloudflare Dashboard 的布局设计".

FINISH: unreviewed and undocumented is unfinished; this round ends with the finish review, the verdict, DESIGN.md, and a written M1-B acceptance record.
