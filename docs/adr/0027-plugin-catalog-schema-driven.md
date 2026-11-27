# 插件目录改为部署探测、schema 驱动与拒绝清单

> 状态：accepted（2026-11-22）。取代 ADR-0024。M2.5 实施。2026-11-25 由 [ADR-0031](0031-manage-plugin-metadata.md) 修订：`plugin_metadata` 开始托管，元数据边界不再适用。
>
> 2026-11-27 修订：认证插件的「身份链路覆盖」改为 `cardo` 默认策略，`native`/`hybrid` 按部署开放，见 [ADR-0032](0032-gateway-identity-modes.md)；插件目录扩展为插件包/覆盖，见 [ADR-0033](0033-plugin-packages-and-panel-installation.md)。

## 背景

M2 的插件目录是代码内写死的 8 个插件与手写表单。实际部署的 APISIX 3.21 装载 109 个 HTTP 插件和 5 个 stream 插件，且 Admin API 一次就能返回全部已装载插件的 JSON schema（`GET /apisix/admin/plugins?all=true`）。手写全量表单不可维护，只保留 8 个又让网关能力显得单薄。

## 决定

- **目录按部署探测**：部署探测时同步 `plugins/list`、`plugins?all=true` 与版本，缓存插件清单与 schema 哈希；预检要求本次发布用到的插件仍在该部署的已装载清单内。目录不是全局写死的表，因为 `config.yaml` 的 `plugins:` 会替换默认清单。
- **三层交付**：
  1. **类型化表单**（约 20–24 个高频插件，清单见 M2.5 方案）：字段、类型、必填、枚举与错误提示由我们定义，校验最严格。
  2. **schema 驱动通用表单**：其余已装载插件由 APISIX schema 生成表单，服务端仍做类型与必填校验；保存前再调 `POST /apisix/admin/schema/validate/{复数资源}` 兜底。
  3. **拒绝清单**：执行任意代码或暴露内部接口的插件不开放，包括 `serverless-pre-function`、`serverless-post-function`、`ext-plugin-pre-req`、`ext-plugin-post-req`、`ext-plugin-post-resp`、`inspect`、`ai`、`public-api`、`example-plugin`、`grpc-transcode`、外部函数插件。
- **目录项携带位置与依赖**：每个插件声明可用位置（route/global/consumer_group/stream）、依赖（消费者身份、认证、上游 scheme）与是否有 `metadata_schema`；表单按位置过滤。`cors` 仅允许路由级；`acl`/`consumer-restriction`/`attach-consumer-label` 依赖消费者；`kafka-proxy` 要求 kafka 上游；消费者组只允许非认证插件。
- **元数据边界**：27 个插件带 `metadata_schema`，本期不托管 `plugin_metadata`；这些插件的路由/消费者配置可用，仅元数据项标"部分支持"，矩阵逐项说明。
- **认证插件不进入用户目录**：`key-auth`、`forward-auth`、`consumer-restriction` 由保护类型与路由绑定生成；`basic-auth`、`jwt-auth`、`hmac-auth`、`oauth2`、`openid-connect`、`ldap-auth` 等认证插件在矩阵中标注"由 Cardo 身份链路覆盖"。
- **由一等字段编译的插件只读**：`forward-auth`、`key-auth`、`consumer-restriction`、`traffic-split`、`proxy-rewrite` 的系统段不出现在用户表单里；同一插件若同时有系统段与用户段，系统段强制且不可覆盖。
- **`_meta` 不开放**：其中包含 `pre_function` 等代码钩子，schema 驱动表单必须递归排除。
- **APISIX schema 是第二道校验，不是唯一校验**：APISIX 对 `upstream.type` 等字段不做枚举校验，类型化表单必须自己拦住非法值。

## 考虑过的替代方案

- **维持 8 个手写插件**：最可控，但无法回应"网关能力单薄"，每加一个插件都要改前后端与契约。否决。
- **全部 schema 驱动、取消类型化**：实现最省，但高频插件的错误提示、枚举约束与安全默认值都无从表达，用户体验与防误配能力会明显下降。否决。
- **开放原始 JSON 编辑器**：能力最全，但绕过表单校验，且与对账、审计、克隆的可解释性冲突。否决。

## 后果

- 插件目录随部署而异；同一份配置在插件未装载的部署上发布会被预检阻断。
- 覆盖矩阵（`docs/APISIX-能力覆盖矩阵.md`）成为"不再单薄"的量化标准：每个已装载插件都要有支持方式或明确的拒绝理由。
- 插件 schema 升级可能改变表单；升级 APISIX 后需要重新探测并复核矩阵。
