# 网关配置编译与发布快照

> 状态：accepted（2026-11-19）。

网关配置分四层：管理模型（`gateway.applications/routes/clusters/destinations`）、YARP 行为扩展（`routes.yarp`、`clusters.yarp`、`destinations.metadata`）、发布快照（`gateway.config_snapshots` + `gateway.published_pointer`）、运行时状态（进程内）。运行时只读 pointer 与快照，不逐表读取管理模型。

快照载荷是平台自己的版本化契约，不是 YARP 对象图：

```json
{
  "routes": [ { "routeId": "...", "clusterId": "...", "order": 0,
                "match": { "hosts": [], "path": "...", "methods": [] },
                "transforms": [], "metadata": { "mc609.policy": "sha256:..." } } ],
  "clusters": [ { "clusterId": "...", "loadBalancingPolicy": "RoundRobin",
                  "destinations": {}, "metadata": {} } ],
  "policies": { "sha256:...": { "protection": "bearer", "resource": "...",
                                 "requiredScopes": [], "stripAuthorization": true } }
}
```

- 路由/集群按稳定 ID 排序，metadata 键排序；同一管理状态产生同一载荷哈希。
- 载荷不含版本号与时间；`schema_version`、`yarp_version`、`hash`、`source`、`created_at/by` 在快照行上。
- 管理模型与快照由 EF 在管理事务内写入；运行面由 Dapper 只读。
- 平台策略放在快照顶层 `policies`，以指纹索引；YARP 的 string metadata 只放指纹。

## 考虑过的替代方案

- **阶段 4 直读管理表**：实现短，但运行面与字段演进耦合，阶段 5 发布/回滚与阶段 8 多实例都要重写。被否决。
- **纯列建模 YARP 全部字段**：每个 YARP 字段进入平台都要迁移，YARP 升级时表单未展示的字段无法保留。被否决。
- **整体 JSON 文档**：失去引用完整性、唯一约束、共享引用与影响分析。被否决。
- **把强类型策略放进 YARP metadata**：YARP 2.3.0 契约不允许。被否决。

## 后果

- 阶段 5 只把“何时编译并切换 pointer”从保存改为发布；阶段 6 只把 `yarp` 常用键提升为表单；阶段 8 各实例轮询 `pointer.version` 即可。
- YARP 升级后即使载荷相同也重新编译一版（`yarp_version` 不同）。
- 快照保留数量由 `Gateway:SnapshotRetention` 控制，pointer 引用的快照不删除。
