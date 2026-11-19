# 网关模块边界与令牌交换抽象

> 状态：accepted（2026-11-19）。

新增 `Mc609.Gateway` 模块，承载网关运行面（YARP 接入、快照加载、端口隔离、令牌中间件）与网关管理服务（应用/路由/集群/目标实例、编译、发布、引用校验）。依赖方向固定为 `Host → Management → Gateway → Platform → Data → Shared`；`Gateway` 不引用 `IdP` 与 `Management`，`Platform` 不引用 `IdP`，`IdP` 不引用 `Management`。

网关兑换 opaque 令牌只依赖 `Mc609.Shared.Abstractions.IOpaqueTokenExchange`。实现 `OpaqueTokenExchange` 放在 `Mc609.IdP`，由 Host 同时注册 Gateway 与 IdP；Gateway 通过契约读取结果，不接触 IdP 的存储与实体内部。管理面需要跨侧引用校验（删除资源/Scope 前检查路由）时，由 `Mc609.Management` 同时引用 IdP 与 Gateway 完成编排，检查逻辑仍写在 Gateway 的 `GatewayReferenceService`。

平台策略（保护类型、资源标识、必需 Scope、剥离 Authorization）不放进 YARP 的 `RouteConfig.Metadata`；后者只能存 `string → string`。策略以指纹为键存放在快照顶层 `policies`，路由 metadata 只写指纹，运行时由端点约定把强类型策略附加到 ASP.NET Core endpoint metadata。

## 考虑过的替代方案

- **网关独立进程**：能让故障域隔离，但偏离“代码层解耦、进程级合并部署”基线，也增加本机演示与配置复杂度。被否决，保留同进程双端口。
- **Gateway 直接引用 IdP 调用兑换服务**：实现最短，但破坏模块依赖单向，IdP 的变更会直接扩散到网关运行面。被否决。
- **在 Shared 中放兑换实现**：Shared 无数据库与签名能力，且会让业务契约与运行实现混在一起。被否决。
- **把强类型策略塞进 YARP metadata**：YARP 2.3.0 的 metadata 契约限制为 string → string，强塞需要序列化并且每次请求解析 JSON。被否决。

## 后果

- `AGENTS.md` 第 8 节的依赖链补充 `Gateway` 层，并明确“Gateway 不引用 IdP/Management”。
- 网关与管理面的代码评审以依赖方向为硬性约束；跨模块协作必须经 Shared 契约或 Management 编排。
- 阶段 5 的发布流程、阶段 8 的多实例轮询都只改运行面触发方式，不改变模块边界。
- 策略指纹变化会进入 YARP 的 RouteConfig.Metadata，触发端点重建；只改保护类型或 Scope 也能生效。
