# 0047：网关注册表用类型 + 能力策略区分托管与外部

- 状态：accepted
- 日期：2026-12-05
- 契约：[重构-Phase3-网关注册表契约](../重构-Phase3-网关注册表契约.md)
- 相关：[平台架构](../平台架构.md) §6、§13.2；[ADR-0045](0045-infrastructure-platform-and-three-plane-architecture.md)

## 背景

Phase 2 完成后，控制面已经能对多套 APISIX 实例编译、发布与检测漂移，但所有实例被当作同一种“部署”：
插件安装、证书推送、漂移收敛与注销清理默认都可用。平台定位要求区分 Cardo 纳管的网关与运营方自管的网关，
并让“注册表统一”不等于“执行权限统一”。同时，Phase 3 不接受把 APISIX 安装/升级提前塞进控制面。

## 决定

1. **类型是注册属性，不是权限系统替代。** `GatewayDeployment.Kind` 取 `managed` / `external`；现有表与实体名保留，Phase 6 收口时再统一改名，避免把机械重命名混进能力模型。
2. **能力实时计算，不落第二份真相。** `GatewayCapabilityPolicy` 按类型、`plugin_installations_enabled`、`certificate_push_enabled` 计算 `configure/publish/reconcile/pluginInstall/certificatePush/agentEnroll/deregisterMode`。所有写操作在服务端先过策略，再走现有发布、插件、代理、证书与注销链路。
3. **External 是只读配置面 + 报告面。** External 不允许漂移收敛、单项修复、插件安装与代理入网；注销只移除 Cardo 注册，不读取凭据、不访问 Admin API、不删除数据面资源。证书推送默认关闭，运营方可显式开启。
4. **Managed 保持现有执行能力。** 发布、插件安装、代理入网、证书推送与注销清理按现有实现；漂移仍为人工 reconcile，自动收敛留到 Phase 5 与告警/观测一起做。
5. **跨环境注册表是查询与核对面。** 新增 `GET /api/gateway/registry` 与 `/gateway/registry` 页面；注册信息修改走独立 `PUT /registry`，名称/URL/排序仍在实例编辑中，避免两个入口互相覆盖。
6. **`cardo-auth` 版本是声明值。** APISIX 3.21 的插件清单不返回 Lua 插件版本；注册表记录声明版本，探测只确认插件是否装载，不把声明值伪装成运行时校验。
7. **不保留存量注册数据。** 迁移只为旧行提供默认值；本机验收可清空 gateway 数据重建。

## 考虑过的替代方案

- **新建独立 `Gateway` 注册表 + 外键到部署表**：引入 1:1 重复模型和双写，拒绝。
- **只用 `kind` 布尔判断，不建能力策略**：调用点会各自判断，外部网关仍可能通过某个入口执行生命周期动作，拒绝。
- **External 注销也清理受管资源**：可能误删运营方资源，拒绝。
- **Phase 3 做自动收敛**：需要告警、冷却与回滚策略配合，提前做会把风险带进生产配置，暂缓。
- **把 `cardo-auth` 版本写进插件 API 再观测**：需要暴露额外公共端点并改 Lua 插件，Phase 3 不做；版本矩阵留在声明 + 装载事实。

## 后果

- 正面：多网关注册、类型与能力在 API/UI 一致可见；外部网关不会被误收敛或误删；托管网关保持现有行为。
- 代价：能力位是派生值，读模型需要同时取部署、能力档案与代理计数；Phase 4 的 APISIX 生命周期动作必须继续走同一策略。
- 遗留：自动收敛、网关日志/指标读取在 Phase 5；`GatewayDeployment` → `Gateway` 与 IA 统一在 Phase 6；存量注册不做产品级迁移。
