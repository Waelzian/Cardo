---
version: 1
slug: "certificate-center"
primary_target: "web/src/panel/pages/certificates"
related_targets: ["web/src/panel/pages/gateway/certificate-bindings/CertificateBindingsPage.tsx", "web/src/panel/pages/certificates/issuers/CertificateIssuersPage.tsx"]
---
> 2026-12-06 方向已替换：Phase 6 采用「瑞士信号（日间默认）+ 精密海图（夜间）」，本文件仅作迁移对照；现行页面规范见 [docs/Phase6-页面细节设计规范.md](../../docs/Phase6-页面细节设计规范.md)。


# 证书中心方向契约（2026-12-05）

> 沿用 2026-11-29 确认的「聚焦操作」，不引入新视觉方向。功能与接口见 [证书中心与网关绑定契约](../../docs/证书中心与网关绑定契约.md)。

## 范围与任务

定位并维护平台级 TLS 证书：上传/自动签发、查看材料版本与到期、绑定到多个网关、查看每个网关的推送状态、管理 ACME 签发配置。证书不是网关实例的子资源；网关页只展示“这张证书在我这里怎么用”。

## Direction contract

THESIS: 证书中心是资产目录，不是网关详情页的第二套证书表单。列表负责定位证书，详情负责签发与附件，网关绑定页负责单个网关的 TLS 语义。

OWN-WORLD: 深色连续面、细线分区、薄荷色主操作；状态用文字与既有 `StatusBadge` 语义（已签发/签发中/失败/推送失败/推送关闭），不新增颜色含义。证书名与指纹用等宽字，私钥只显示指纹。

STORY: 管理员先看到“有哪些证书、是否到期、绑定到几个网关”，再进入详情看材料版本和每个网关的推送状态；需要改 SNI/用途时去目标网关的绑定页，避免把网关参数写回证书资产。

FIRST VIEWPORT: 无环境/部署选择器；页面自带两个 Tab（证书/签发配置）、四格摘要、搜索与来源/状态筛选、密排表格。详情用 `WorkspaceHeading` + `WorkspaceSection`：签发信息、材料指纹、网关绑定表；主操作是编辑/续期/绑定，删除只在无绑定时可用。

FORM: 聚焦操作；复用 `ResourceTable`、`Modal`、`FormField`、`ConfirmDialog`、`EmptyState`、`TableSkeleton`。绑定弹层固定展示目标网关与推送开关；ACME 证书在推送关闭的网关上禁用保存并说明原因。

FINISH: 空、错误、加载与窄屏保留筛选与当前上下文；绑定/解绑/材料更新后刷新证书与绑定摘要；旧 `/gateway/certificates` 与 `/identity/certificate-issuers` 重定向到 `/certificates`。
