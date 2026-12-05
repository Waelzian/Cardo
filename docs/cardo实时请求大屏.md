# Cardo 实时请求地图大屏（Real-time Traffic & Security Map）开发任务书

请基于 Cardo 现有技术栈（**APISIX 多网关 + ClickHouse + Control Plane + 单仓库双入口前端 `web/`**），实现“实时全球/国内请求飞线与安全拦截大屏”功能。

---

## 一、 核心架构与数据流约束（严格遵守）

1. **零新增重型中间件**：严禁引入 Flink/Kafka/Spark。完全复用现有 `APISIX -> ClickHouse -> Control Plane -> SSE -> 前端大屏` 链路。
2. **边缘打标与分层采样（APISIX 侧）**：
   * 开启 APISIX `real-ip` 插件，确保从 `X-Forwarded-For` / `CF-Connecting-IP` 提取真实客户端 IP。
   * **安全拦截流量（HTTP Status 401 / 403 / 429）**：**100% 全量**异步批量写入 ClickHouse。
   * **正常业务流量（HTTP Status 200 / 3xx）**：支持按配置比例采样（默认全量，高并发可配 `10%` 采样）异步批量写入 ClickHouse 实时流表。
3. **按需激活与微批聚合（Control Plane 侧）**：
   * 后台运行一个秒级聚合任务（Tick = 1s），查询过去 1 秒窗口的增量流量。
   * **零观看零开销原则**：当没有前端大屏客户端建立 SSE 连接时，后台聚合协程必须处于**休眠状态**，严禁空转查询 ClickHouse。
   * 单次推送限制 **Top 100** 条聚合后的活跃/攻击飞线流，防止高并发下前端渲染卡顿。

---

## 二、 存储层设计（ClickHouse 表结构）

请在 ClickHouse 初始化脚本中新增或复用以下轻量级实时流表（保留 24 小时用于大屏实时回放与飞线聚合，历史安全审计仍走 `cardo_gateway_reject_logs`）：

```sql
CREATE TABLE IF NOT EXISTS cardo_gateway_access_stream (
    timestamp DateTime64(3),
    gateway_id LowCardinality(String),
    route_id LowCardinality(String),
    client_ip String,
    status UInt16,
    reject_reason LowCardinality(String),
    request_path String
) ENGINE = MergeTree()
PARTITION BY toYYYYMMDD(timestamp)
ORDER BY (timestamp, gateway_id, status)
TTL toDateTime(timestamp) + INTERVAL 24 HOUR DELETE;
```

---

## 三、 Control Plane 后端开发规范

### 1. 双引擎高精度 GeoIP 解析器（核心模块）
在 Control Plane 内存中加载两个离线库（支持热更新或启动加载），并前置一个 **LRU Cache（如容量 50,000，TTL 1 小时）** 缓存 IP 解析结果：
* **库 A**：`GeoLite2-City.mmdb`（负责全球国家/城市/经纬度识别，支持 IPv4 & IPv6）。
* **库 B**：`ip2region.xdb`（负责国内 IPv4 高精度省、市、运营商识别）。
* **静态省市坐标映射表**：内置一份精简的中国省/市中心点经纬度字典（因为 `ip2region` 返回文本格式如 `中国|0|广东省|深圳市|电信`，需映射为标准经纬度 `[lng, lat]` 供飞线绘制）。

**解析路由算法（必须严格按此逻辑实现）**：
```text
function ResolveGeoIP(ipStr):
    1. 查 LRU 缓存，命中则直接返回 GeoResult。
    2. 过滤内网/保留 IP（127.0.0.1, 10.x, 192.168.x, 172.16-31.x），标记为 "内网/局域网" 并赋予默认坐标。
    3. 先调用 GeoLite2-City.mmdb 查询 ipStr：
       - 获取 countryCode（如 "CN", "US"）、countryName、cityName、latitude、longitude。
    4. 判断分支：
       - IF countryCode == "CN" AND isIPv4(ipStr):
           调用 ip2region.xdb 查询 ipStr -> 解析出 province（省）、city（市）、isp（运营商）。
           使用国内省市经纬度映射表获取高精度 [lng, lat]（若市级未命中则降级到省会坐标，再降级到 GeoLite2 坐标）。
           组装结果：{ country: "中国", province, city, isp, lng, lat, source: "ip2region" }
       - ELSE (海外 IP 或 IPv6):
           直接使用 GeoLite2-City.mmdb 的结果。
           组装结果：{ country: countryName, province: subdivision, city: cityName, isp: "", lng: longitude, lat: latitude, source: "geolite2" }
    5. 写入 LRU 缓存并返回。
```

### 2. 网关节点地理坐标元数据
* 在 `Gateways` 数据模型中增加可选字段：`region_label`（如 `"华东-上海节点"`）、`longitude`、`latitude`（默认可配全局中心点坐标），作为大屏飞线的**目标落点坐标**。

### 3. 秒级微批聚合与 SSE 推送端点
* **查询 SQL（每 1 秒执行一次，仅在存在活跃 SSE 订阅者时触发）**：
  ```sql
  SELECT
      client_ip,
      gateway_id,
      if(status >= 400, 1, 0) AS is_attack,
      anyLast(reject_reason) AS last_reason,
      anyLast(request_path) AS sample_path,
      count() AS req_count
  FROM cardo_gateway_access_stream
  WHERE timestamp >= now() - INTERVAL 2 SECOND
    AND timestamp < now() - INTERVAL 1 SECOND
  GROUP BY client_ip, gateway_id, is_attack
  ORDER BY is_attack DESC, req_count DESC
  LIMIT 100
  ```
* **接口定义**：`GET /api/panel/telemetry/realtime-map/stream`（`Content-Type: text/event-stream`，需校验管理员权限）。
* **推送事件 Payload 示例 (`event: traffic_frame`)**：
  ```json
  {
    "timestamp": 1733291500,
    "summary": {
      "total_qps": 428,
      "blocked_qps": 19
    },
    "arcs": [
      {
        "src_ip": "113.108.x.x",
        "src_label": "中国 · 广东省 · 深圳市 (电信)",
        "src_coords": [114.0579, 22.5431],
        "dst_gateway_id": "gw-sh-01",
        "dst_label": "华东网关-01",
        "dst_coords": [121.4737, 31.2304],
        "is_attack": false,
        "count": 45
      },
      {
        "src_ip": "45.33.x.x",
        "src_label": "United States · Fremont",
        "src_coords": [-121.9886, 37.5483],
        "dst_gateway_id": "gw-sh-01",
        "dst_label": "华东网关-01",
        "dst_coords": [121.4737, 31.2304],
        "is_attack": true,
        "reject_reason": "TOKEN_REVOKED",
        "sample_path": "/api/v1/admin/users",
        "count": 12
      }
    ]
  }
  ```

---

## 四、 前端开发规范（`web/src/panel/`）

1. **构建隔离与懒加载**：
   * 严格遵循单仓库双入口边界，大屏代码仅放在 `web/src/panel/pages/RealtimeMap/` 下，严禁被 `portal` 引用。
   * 地图渲染库（推荐 `echarts` + `echarts-gl` 或 `@antv/l7`）及世界/中国 GeoJSON 边界数据**必须使用动态懒加载（`lazy import`）**，避免增大常规管理面板的首屏体积。
2. **核心视觉与交互要求**：
   * **双视图切换**：支持“全球视图（World Map）”与“国内视图（China Map）”一键平滑切换。
   * **飞线视觉分级**：
     * 正常业务流量（`is_attack: false`）：青蓝色（`#00E5FF`）流光飞线，线宽随 `count` 对数缩放。
     * 安全拦截流量（`is_attack: true`）：警示红（`#FF3B30`）脉冲涟漪 + 高亮告警飞线。
   * **侧边实时情报流**：大屏右侧展示实时滚动的拦截告警卡片（展示 `src_label`、`src_ip`、`reject_reason`、`sample_path`），支持点击 IP 一键加入网关黑名单。
   * **连接生命周期管理**：页面卸载（`unmount`）或浏览器标签页隐藏时主动关闭 `EventSource` 连接，释放后端采样负载。

---

## 五、 交付验收标准
1. 单元测试覆盖 `ResolveGeoIP` 函数：验证国内 IPv4 走 `ip2region` 输出省市与运营商、海外 IPv4 与任意 IPv6 走 `GeoLite2` 输出国家与坐标。
2. 验证无前端打开大屏时，Control Plane 后台不产生 ClickHouse 查询。
3. 模拟并发正常请求与 401/403 拒绝请求，大屏能在 1~2 秒内渲染出对应颜色的飞线与右侧中文地名/运营商标签。
