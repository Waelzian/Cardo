# 能力档案与数据面适配器

> 状态：accepted（2026-11-27）。把「APISIX 3.21 + 固定插件表」从代码假设变成部署级运行时数据。

## 背景

当前代码多处假设 APISIX 3.21、109 个 HTTP 插件、5 个 stream 插件、`plugin_metadata` 的 `schema/validate` 返回 500 等。升级 APISIX 或换数据面需要改代码；不同部署的插件/stream 能力也无法在编译期区分。

## 决定

- **能力档案**：每个部署探测并保存 APISIX 版本、HTTP/stream 插件、stream 模式、Control API、schema 差异、探测时间、目录 hash、警告（`gateway.deployment_capabilities`）。
- **编译与 UI 按能力过滤**：没有的插件不展示、不支持的字段不生成、版本不匹配给警告或阻断；升级后重新探测并生成差异报告。
- **数据面适配器**：定义 `IGatewayDataPlane`（`Probe / List / Get / Validate / Apply / Delete`），`ApisixDataPlane` 实现；编译/发布/漂移依赖接口，不直接依赖 `ApisixAdminClient`。
- **本期不实现第二个数据面**；接口边界用于未来适配与测试替身。
- **版本兼容矩阵**：3.21 为已验证基线；其他版本按能力档案探测，未验证字段给警告；破坏性差异阻断发布。

## 考虑过的替代方案

- **继续硬编码版本/插件表**：实现简单，但每次升级都要改代码。否决。
- **现在就做多厂商适配（Envoy/Kong）**：投入大、业务价值低，且会稀释 APISIX 能力。否决；只留接口。
- **只做版本探测、不做适配器**：能解决升级问题，但 APISIX 特有逻辑仍散落在服务层。否决；接口边界一起做。

## 后果

- 新增 `gateway.deployment_capabilities` 与探测差异报告；编译/发布/漂移服务改为依赖 `IGatewayDataPlane`。
- 需要维护版本兼容矩阵与 schema 差异清单；升级 APISIX 后必须重新探测。
- 适配器重构会增加一次较大范围的代码调整，但为后续数据面与测试替身留下边界。
