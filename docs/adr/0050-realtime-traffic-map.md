# 0050 实时请求大屏：边缘流表、GeoIP 双引擎与按需 SSE

- 状态：accepted（2026-12-05）
- 关联：[实时请求大屏任务书](../cardo实时请求大屏.md)、[平台架构](../平台架构.md) §9、[Phase 5 契约](../重构-Phase5-审计与可观测契约.md)、ADR-0049

## 背景

网关已有 30 天采样的 `cardo.gateway_logs`，但它为长期审计设计：采样率高、无客户端 IP，无法支撑“实时全球/国内飞线 + 点击 IP 拉黑”。负责人要求复用现有 `APISIX → ClickHouse → Control Plane → SSE → 前端` 链路，不引入 Flink/Kafka/Spark。

## 决定

1. **新增 24 小时流表 `cardo.gateway_access_stream`**：记录 `occurred_at`、`gateway_id`（部署 ID）、`route_id`、`client_ip`、`status`、`reject_reason`、`request_path`、`sample_rate`。MergeTree 按天分区，TTL 24 小时。审计表 `gateway_logs` 保持不记录完整 IP。
2. **边缘分层采样**：`cardo-auth-logger` 增加独立 `stream` 通道；401/403/429 与 5xx 100% 写入，正常流量默认 100%（`Stream:SampleAllow` 可降到 0.1）；stream 微批 500ms，审计日志仍 2s。`real-ip` 由编译期作为系统插件注入，用户不可覆盖。
3. **按需聚合**：`Cardo.Observability.RealtimeMap` 的 Hub 只在存在 SSE 订阅者时启动 1s 循环；没有观看者时零 ClickHouse 查询、零 GeoIP 解析。每次推送 Top 100 飞线与总量，按 `sum(1/sample_rate)` 估算 QPS 并标注采样状态。
4. **GeoIP 双引擎**：GeoLite2-City.mmdb 负责全球与 IPv6；ip2region（v2/v3 xdb）负责中国 IPv4 的省/市/运营商；国内城市经纬度使用构建期生成的嵌入 JSON。LRU 50,000 条、1 小时 TTL。文件由负责人本地提供，缺失时应用启动、状态接口报告 `geoip_unavailable`。
5. **网关落点与拉黑**：`GatewayDeployment` 增加 `RegionLabel/Longitude/Latitude`；大屏通过 `IGatewayMapNodeProvider` 读取。拉黑写入该网关全局 `ip-restriction.blacklist` 并保存，**不自动发布**；发布动作仍走既有发布与 Step-up 流程。
6. **前端**：`web/src/panel/pages/realtime`，ECharts 与 `/geo/*.json` 动态加载；正常流量青蓝 `#00E5FF`、拦截红色 `#FF3B30` 只用于数据层，壳层沿用「聚焦操作」令牌。

## 理由

- **与审计分层一致**：长期审计保留低采样、无 PII；实时大屏用 24h 高保真流表，二者互不污染。
- **零观看零开销**：大屏是偶发盯屏场景，常驻 1s 聚合会持续消耗 ClickHouse；订阅者驱动的生命周期避免空转。
- **双引擎互补**：GeoLite2 覆盖全球与 IPv6，ip2region 提供国内省市/运营商与更准的城市坐标。
- **拉黑沿用发布模型**：全局插件是草稿；自动发布会把其他未审阅变更一起推送到数据面，违反现有发布契约。

## 考虑过的替代方案

- **Kafka/Flink**：能处理更高吞吐，但引入新的常驻中间件与运维面，任务书明确禁止。
- **把 IP 写入 30 天审计表**：会让长期审计承担 PII 留存与体积成本；已确认只在新表保留 24 小时。
- **APISIX 内置 `clickhouse-logger`**：无法按状态码做 100%/采样分层，也无法复用现有审计采样与指标。
- **前端直连 ClickHouse**：会把数据面查询与凭据暴露给浏览器；控制面只读聚合仍是唯一边界。
- **自动发布拉黑**：需要 Step-up，且会把同一网关的其他待发布变更一并推送；改为保存 + 明确提示。

## 后果

- ClickHouse 新增一张 24h 表，正常流量 100% 时写入量显著高于审计表；高并发部署应把 `Stream:SampleAllow` 降到 0.1，并在页面显示采样徽标。
- 只有已重新发布、带上新 `cardo-auth-logger` 配置的网关会产生流表数据；升级后需发布一次。
- GeoIP 文件缺失或版本过旧时，飞线不可用但控制面不受影响；运营通过 `tools/check-geoip.ps1` 与状态接口排查。
- 新增 `tools/realtime-map-accept.ps1`；按项目契约不新建单元测试项目。
