---
version: 1
slug: "m1b-identity-portal"
primary_target: "web/src/panel/pages/identity"
related_targets: ["web/src/panel/pages/identity/users/UsersPage.tsx", "web/src/panel/pages/auth/PanelLoginPage.tsx", "web/src/panel/pages/settings/PlatformSettingsPage.tsx", "web/src/portal/pages", "web/src/portal/pages/LoginPage.tsx", "web/src/portal/pages/SelectAccountPage.tsx", "web/src/portal/pages/ConsentPage.tsx", "web/src/portal/pages/account/AccountLayout.tsx", "web/src/panel/pages/setup/SetupPage.tsx", "web/src/panel/pages/NotFoundPage.tsx", "web/src/portal/pages/NotFoundPage.tsx"]
---
> 2026-12-06 方向已替换：Phase 6 采用「瑞士信号（日间默认）+ 精密海图（夜间）」，本文件仅作迁移对照；现行页面规范见 [docs/Phase6-页面细节设计规范.md](../../docs/Phase6-页面细节设计规范.md)。


# M2.8 方向契约 — 身份、门户与账户

> 2026-11-29 确认「聚焦操作」。同时覆盖初始化向导及 403/404；设计规格见 [UI 重构方案](../../docs/UI重构方案.md)。

## 范围与任务

Operate。管理员扫读用户、组、角色、客户端、资源、Scope、签名密钥、签发与设置，完成相应编辑；员工办理登录、MFA／通行密钥、选账号、同意、设备激活、注册、邀请、邮箱验证和账户自助。保留协议跳转、权限、再认证、原流程和默认简体中文；门户不展示无关组织数据。

## Direction contract

THESIS: 一屏完成一件明确的事。身份管理给密集索引和复杂表单相应空间；门户直接展示当前任务，不把所有内容包进居中卡片。

OWN-WORLD: 两类用户共享连续深色表面、同一表单语言、薄荷色主操作和可见焦点；员工页只保留品牌、语言和任务导航，不复用管理侧栏。

STORY: 管理员编辑时始终能核对当前账号、状态与操作后果；员工在继续前看懂使用哪个账号、正在访问哪个应用、将授予何种权限。成功与跳转由真实协议结果决定。

FIRST VIEWPORT: 身份列表先给标题、筛选与语义表格，复杂编辑占据完整内容区；手机门户以品牌、任务标题和必要上下文开场，主操作靠近任务末尾，拒绝或替代路径明确可见。窄屏表单单列，不能遮住错误、聚焦对象或长文案。

FORM: 聚焦操作；第二轮对照，挑战者 digital-design-canon-metro-typographic-tiles；seed:8ca1f302828b3a6b。负责人选择「聚焦操作」。

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance.
