---
version: 1
slug: "web-src-pages-gateway"
primary_target: "web/src/pages/gateway"
related_targets: ["web/src/components/shell/DeploymentScopeSelect.tsx"]
---

# Surface brief — M2 gateway control

> **2026-11-27**：视觉方向将在 M2.8 全站 UI 重构中替换；本契约描述现任实现，待新方向确认后重写，不作为新页面的方向依据。见 [docs/UI重构方案.md](../../docs/UI重构方案.md)。

## Scope

Operate. Nine gateway surfaces under the "网关" rail group: environments & deployments (including clone/offline), applications, routes (HTTP + L4), upstream clusters, certificates (manual + ACME read-only), consumers/consumer groups and credentials, global plugins (with a plugin-metadata tab for `plugin_metadata`), releases, and drift/reconcile. A top-bar environment + deployment selector scopes every deployment gateway page and writes `?env=&dep=`. Platform settings adds certificate issuers. Overview gains a gateway summary. No session protection or audit query pages in this round.

## Audience and job

Platform/IT administrators and application owners keep one APISIX deployment per environment correct: bind an application to an IdP resource, declare routes and scopes, point them at upstream clusters, review the derived changeset, publish asynchronously, and read the release steps, compensation, and drift report when something fails. The same person often debugs a single deployment under time pressure, so the selector and the leaf must answer "where am I and what changed" without leaving the page.

## Action and proof

First action: pick environment and deployment, then scan the deployment's records and act in the detail leaf. Proof is backend state: a published release shows `converged` with every managed resource applied; a blocked precheck names the failing resource; a failed apply shows the compensated steps and `rolled_back`; a drift report lists missing/modified/orphan resources; clone produces new IDs and no shared entities. Nothing is claimed as applied before the release detail says so.

## Constraints

The Monochrome Hinge and Cloudflare layout from DESIGN.md: near-black ground, graphite panels, hairlines, one white primary action, 44px rows, 30px controls, detail leaf with hinge and C+pin. No chromatic accents; state uses shape + label. Bilingual zh/en, Simplified Chinese default. WCAG 2.1 AA, keyboard-complete, visible focus. Desktop-first with leaf stacking below 1024px. The environment + deployment selector is the only new shell control; it must not duplicate page headings. Publishing, rollback, reconcile, and credential changes use the existing step-up flow. Draft saves never read as applied.

## Direction contract

THESIS: A gateway deployment is one configurable organism; the administrator reads its draft as an index and pivots into the same leaf, while the changeset and release record make the distance between draft and runtime explicit. The category default of a cluster dashboard of cards is refused; this stays an index-plus-leaf workbench.

OWN-WORLD: The existing neutral near-black ground, graphite panels, 1px hairlines, Geist, tabular numerals, shaped status marks, and 8px leaf. New vocabulary is limited to the environment/deployment selector, a release step table with before/after hashes, a diff list that groups added/modified/removed without color, the plugin shelf-plus-stack workbench (a parts shelf and a stack of configured blocks, never a wall of form cards), and a plugin-metadata tab that keeps the index-plus-leaf table and opens the schema-driven form in a modal instead of inventing a second editor language.

STORY: The administrator always knows which environment and deployment the page is scoped to, what the draft contains, what the next publish will change, and whether the runtime actually converged.

FIRST VIEWPORT: Rail with the 网关 group active; top bar carrying breadcrumb, environment + deployment selector, language toggle, account. Page header, four-cell summary strip (deployments, health, routes, drift), the page's tab or toolbar, then a table card and the right 340px leaf with hinge and C+pin.

FORM: Extension of the committed The Monochrome Hinge; seed: none (pinned) — "不要青铜，走黑白简约风格" and "我比较喜欢 Cloudflare Dashboard 的布局设计". Page shapes follow docs/M2-方案.md §11.

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance.

## Unresolved decisions

None blocking. The selector's compact form (two native selects in the top bar) and the release step table's density are implementation details inside the established system; both are recorded in DESIGN.md after the rendered check.

2026-11-25: the plugin-metadata tab is a sibling tab on the global-plugins page and keeps the same index-plus-leaf body; editing opens the schema form in the shared modal (form/JSON toggle), so no new page shape or visual vocabulary was introduced.

2026-11-25 (polish): the access-rule table compresses to five columns, folds application + access type into the name subline, and becomes labeled record cards under 720px; the toolbar wraps on mobile and names each select's scope in its first option; page-scoped summary labels replace ambiguous counts, and the list gains error/retry plus an empty-state creation action. The plugin shelf adds a 常用 / 全部 scope toggle with a twelve-plugin common drawer, boundary badges, and a one-line scope note; the narrow workbench gives the shelf a 46% / min 300px row, hides the drag grip, and drops the block value summary. No feature was removed and no new colour or page shape was introduced.
