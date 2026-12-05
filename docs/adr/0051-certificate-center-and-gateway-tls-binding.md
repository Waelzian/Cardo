# 证书中心上移与网关 TLS 绑定

> 状态：accepted（2026-12-05）。修订 [0047](0047-gateway-registry-kind-and-capability-policy.md) 中“证书中心属于网关模块”的实现位置；证书中心能力本身仍归 Control Plane。

## 背景

证书签发、ACME 订单、续期、DNS 凭据和私钥存储原本全部位于 `Cardo.GatewayControl`，证书实体带 `DeploymentId`，同一张证书无法复用于多个网关。Phase 4/5 落地后，`Cardo.Apps`、`Cardo.Observability` 与上游 mTLS 都需要引用证书；继续把证书中心放在网关模块会让其他模块反向依赖网关，并让证书生命周期被网关发布租约和收敛状态绑架。

## 决定

1. **证书中心独立为平台模块** `Cardo.Certificates`，使用 `control.certificates`、`control.certificate_orders`、`control.certificate_issuers`。证书、材料版本、ACME 账户、DNS 凭据、续期与告警输入归它。
2. **网关只保留 TLS 绑定** `gateway.certificate_bindings`：承载 SNI、用途、TLS 协议、客户端 CA/depth、期望/已应用材料版本与推送状态。APISIX `ssls` 资源 ID 使用绑定 ID，不再使用证书 ID。
3. **推送目标抽象**：证书中心定义 `ICertificateTarget`，网关实现 `ApisixCertificateTarget`。证书中心只发出“已签发/材料变化”通知，不感知 release、lease、drift 或部署。
4. **生命周期分离**：证书状态只表达签发（pending/issuing/issued/failed/expiring/expired）；推送状态在绑定上表达（pending/syncing/applied/failed/blocked）。续期不再要求部署开启证书推送，由每个绑定在推送时判断。
5. **证书复用**：同一证书可绑定多个网关；手工证书材料更新后各网关按普通发布生效，ACME 证书签发/续期对开启推送的绑定自动生成 `scope=certificates` 系统发布。
6. **数据不兼容**：本次不迁移旧 `gateway.certificates` 数据，迁移直接重建证书表；本机验收清空证书与 APISIX `ssls` 后重建。
7. **提醒收敛**：删除旧 `CertificateAlertService` 与 `certificate_alert_states`；证书到期/失败与绑定推送失败统一由 Phase 5 平台告警评估与通知。

## 考虑过的替代方案

- **只搬服务、保留每网关一份证书**：无法复用，Apps 仍无法消费，且证书 ID 与部署强绑定；否决。
- **证书中心继续放在 GatewayControl，通过接口给 Apps 用**：Apps 会反向依赖网关模块，违反模块依赖方向；否决。
- **把 SNI/协议/客户端 CA 留在证书实体**：同一证书挂多个网关时这些参数必须按网关覆盖，留在证书上会产生第二份真相；否决。

## 后果

- 新增模块 `Cardo.Certificates`；`Cardo.GatewayControl` 单向引用它。
- 上游 `tls_client_cert_id` 改为 `tls_client_cert_binding_id`；克隆复用证书并新建绑定，备份只保存绑定引用。
- 证书中心页面提升为顶级 `/certificates`，网关侧新增“证书绑定”页；旧 `/gateway/certificates` 与 `/identity/certificate-issuers` 重定向。
- 证书中心写操作需要 `certificates.write`；签发配置继续使用 `platform.settings.*` + MFA；绑定操作使用 `gateway.write`。
- 契约见[证书中心与网关绑定契约](../证书中心与网关绑定契约.md)。
