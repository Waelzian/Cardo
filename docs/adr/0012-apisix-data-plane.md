# 网关数据面采用 APISIX 标准模式

> 状态：accepted（2026-11-21）。身份链路与发布原子性待后续 ADR。2026-11-22 注：插件白名单部分由 [ADR-0027](0027-plugin-catalog-schema-driven.md) 取代；对象映射由 [ADR-0026](0026-gateway-objects-map-to-apisix-resources.md) 明确。
>
> 2026-11-27 修订：「不把 service/route/upstream 暴露给用户」的边界由 [ADR-0034](0034-native-resources-and-field-patches.md) 修订；版本假设与数据面适配器见 [ADR-0035](0035-capability-profile-and-data-plane-adapter.md)。

YARP 是反向代理库，不是网关产品：继续在 YARP 上补齐 Kong/APISIX 级核心能力（重试、熔断、加权、服务发现、分布式限流、插件模型）等于重做一条产品线。决定采用 **.NET 控制面板 + APISIX 标准模式（Admin API + etcd）**：控制面板是系统记录与业务模型的唯一入口，APISIX 是数据面实现细节。

管理模型保留现有的“业务应用 / 路由 / 上游集群 / 目标实例”，编译成 APISIX 配置；不把 APISIX 的 service/route/upstream 直接暴露给用户。APISIX 插件采用受控白名单（约 10–15 个）与 schema 表单，第一版不开放原始 JSON。APISIX/etcd 第一版由外部预置（Compose/Helm），控制面板只负责配置、健康、对账与发布；后续由服务器代理接管安装与升级。

## 考虑过的替代方案

- **继续 YARP 自研**：单一 .NET 运行时，但数据面缺口需要数月到数季度自研，且没有插件生态。被否决——目标是对标 Kong/APISIX 核心能力。
- **Kong OSS**：OIDC、高级限流、Workspaces 在企业版，OSS 边界会直接撞墙。被否决。
- **Envoy Gateway**：适合以 Kubernetes/Gateway API 为主战场的团队；当前是单组织自建、非 K8s 导向。暂不采用。

## 后果

- 引入 etcd、Lua/OpenResty 与双运行时；控制面板需要 APISIX Admin API 客户端、配置编译器、配置漂移对账。
- 现有 `Mc609.Gateway` 的 YARP 运行面不再作为主数据面；身份链路 ADR 决定它是否保留为薄身份边缘。
- 插件能力以“目录 + 白名单”呈现，不做任意插件市场；升级时需同时验证 APISIX 版本与白名单插件兼容性。
