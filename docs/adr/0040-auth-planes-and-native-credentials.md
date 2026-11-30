# 认证平面与原生消费者凭据

> 状态：accepted（2026-11-30）。修订 ADR-0028/0032：把「部署身份模式」与「路由保护类型」统一为认证平面，并把消费者凭据从 key-auth 专用扩展为 APISIX 消费者凭据。

## 背景

ADR-0032 引入 `cardo` / `native` / `hybrid` 三种部署身份模式，但实现仍按部署级 `UsesCardo` 判断插件准入：

- `hybrid` 下 `UsesCardo` 为 true，路由即使选择 `native` 保护也被视为 Cardo 路由，身份插件被拦截并从目录移除。
- 纯 `native` 下 `forward-auth`、`key-auth`、`consumer-restriction` 仍被 `IsSystemGenerated` 永久拦截。
- 消费者凭据只建模了 key-auth；native 模式不编译凭据，`basic-auth` / `jwt-auth` / `hmac-auth` 即使保存也无法认证。
- 路由表单没有 `native` 选项，也没有展示部署身份模式。

结果是「Cardo 与非 Cardo 认证无法区分」和「非 Cardo 认证仍有插件不可用」。

## 决定

### 1. 认证平面

由「部署身份模式 + 路由保护类型」推导 `AuthPlane`：

| 身份模式 | 保护类型 | 平面 |
|---|---|---|
| `cardo` | `bearer` / `api_key` | Cardo |
| `cardo` / `native` / `hybrid` | `anonymous` | None |
| `native` / `hybrid` | `native` | Native |

保存校验、编译、插件目录与前端提示统一调用同一个矩阵；不再用部署级 `UsesCardo` 判断路由级插件。

### 2. 插件准入矩阵

- Cardo 生成：`forward-auth`（bearer）、`key-auth` + `consumer-restriction`（api_key）只在 Cardo 平面生成，禁止手配。
- Native 平面允许手配 `forward-auth`、`key-auth`、`consumer-restriction`。
- 身份插件（`basic-auth`、`jwt-auth`、`hmac-auth`、`oauth2`、`openid-connect`、`ldap-auth`、`opa` 等）只在 Native 平面允许；Cardo/None 平面禁止。
- `traffic-split` 始终由路由分流字段生成，禁止手配；`proxy-rewrite` 允许手配，系统剥离段不可覆盖。
- 全局与消费者组位置不接受认证插件，避免绕过路由级 Cardo 判定。

### 3. 原生消费者凭据

- `gateway.consumer_credentials` 增加 `type`（APISIX 认证插件名）、`identifier`、`config`（非密文字段）、`identity_hash`、`secret_prefix`。
- 新增 `gateway.consumer_credential_secrets`：按 `credential_id + field_path` 保存 Data Protection 密文；明文只在创建响应出现一次。
- 字段集来自 APISIX `consumer_schema`；密文字段来自 schema 的 `encrypt_fields` 与静态密钥表。界面复用 schema 驱动表单，因此后续消费者插件不需要再改领域模型。
- 编译时所有模式都编译凭据：Cardo 的 api_key 仍生成 key-auth 凭据；Native 路由使用同一批消费者凭据。
- `credential_sync`、过期/撤销、备份恢复、基线、观测脱敏全部按类型通用化。

### 4. 界面

- 路由表单读取部署 `identityMode`，在认证区展示模式横幅与切换位置。
- 保护类型按平面分组：Cardo 身份链路（bearer/api_key）、无认证（anonymous）、APISIX 原生认证（native）。
- 插件货架按当前平面显示禁用原因：由 Cardo 覆盖、由保护类型生成、需要原生消费者凭据。

## 后果

- `hybrid` 的 native 路由可以使用 APISIX 认证插件；Cardo 路由仍被拦截。
- 纯 `native` 下 `key-auth` + 消费者 key 凭据、`basic-auth`、`jwt-auth`、`hmac-auth` 可以端到端工作。
- 旧 API Key 凭据迁移为 `type=key-auth`，密文迁入新表；旧备份恢复时缺省按 key-auth 处理。
- Native 平面的认证决策在 APISIX 日志/插件，不在 Cardo 审计；Cardo 只记录模式切换、凭据与配置变更。
- L4 仍只允许 `anonymous`；原生 L4 认证留待后续。
