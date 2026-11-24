# 插件目录采用受控类型化表单，不生成通用 schema 表单

> 状态：superseded by [ADR-0027](0027-plugin-catalog-schema-driven.md)（2026-11-22）。M2 实施；M2.5 改为部署探测 + schema 驱动 + 拒绝清单。

## 背景

产品方案写的是“按 APISIX schema 生成表单”。APISIX 插件 schema 含 `oneOf`、`patternProperties`、`$ref` 与大量嵌套默认值，通用 JSON-Schema 渲染器工作量大，且很难在黑白极简的设计系统里保持一致的表单质量。第一版只需要覆盖内部 HTTP 服务最常见的治理能力。

## 决定

- 代码内维护**受控插件目录**，第一版 8 个：`limit-req`、`limit-conn`、`cors`、`api-breaker`、`proxy-rewrite`、`prometheus`、`opentelemetry`、`request-id`。
  - 更正（2026-11-24）：`opentelemetry` 从未进入类型化目录，当前按 schema 驱动提供；实际类型化目录为 24 个，不含 `opentelemetry`。
- 每个插件有类型化字段、表单与服务端校验；服务端再按 APISIX 实际插件 schema 与部署的已启用插件清单做一次校验。
- 插件只挂在路由上、内联编译；v1 不做应用级 `plugin_config` 继承，不开放原始 JSON。
- `forward-auth` 由保护类型系统生成；`Authorization` 与 `X-Cardo-Route-Id` 的剥离由系统强制，用户插件配置不能覆盖。

## 考虑过的替代方案

- **通用 schema 驱动表单**：能自动跟随 APISIX 升级，但 `oneOf`/`$ref` 的渲染与交互复杂，第一版 UI 质量与工期都不可控。否决。
- **原始 JSON 编辑器**：实现最快，但把 APISIX 细节暴露给用户，违背 ADR-0012。否决。
- **应用级插件默认值 + 路由覆盖**：减少重复，但引入继承与最终生效值的诊断问题；等出现真实重复再加。否决。

## 后果

- 新增插件需要同时改后端契约、前端目录与校验映射；插件清单不会自动跟随 APISIX。
- 插件参数以控制面板的字段为准，APISIX schema 只做兜底校验；升级 APISIX 时需要回归受控目录。
- 插件冲突（例如用户改写 `Authorization`）由系统规则优先，界面上不提供关闭入口。
