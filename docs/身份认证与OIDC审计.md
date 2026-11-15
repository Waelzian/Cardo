# 身份认证与 OIDC 审计

> 审计日期：2026-11-15；代码基线：`71c70d9`。本文合并两次审计结果，是该主题的权威问题记录；后续在此更新状态，不另建副本。
>
> 审计方法：阅读代码、项目方案和协议资料，追踪调用链；未运行应用、动态复现或编写测试。除另行标注外，以下触发过程是基于代码的静态推导，不代表已在运行环境复现。各问题状态见《分档与处理状态》一节，后续代码变化须重新核实。

## 范围与判断标准

覆盖当前已实现的阶段 0–2：初始化、用户与组、角色与权限、密码登录、MFA、Passkey、会话、OIDC 发现、授权与同意、令牌、设备流、UserInfo、撤销、注销，以及相关前端与示例交互。重点检查 IdP 登录与 OIDC 的状态交接。未对未来阶段的未实现功能作缺陷判定。

依据包括[统一身份认证与网关](统一身份认证与网关.md)、[阶段2方案](阶段2-方案.md)、[OIDC安全边界](OIDC安全边界.md)及相关协议标准。P1 表示需要优先处理的认证、授权或管理可用性问题；P2 表示重要功能、协议或安全边界缺陷；P3 表示较低优先级的问题或文档不一致。优先级是本次审计判断，不是已确认的实施方案。

## 分档与处理状态

> 2026-11-15 项目负责人确认分档。状态只在本文件维护；“留档”不等于关闭，达到修复门槛前必须完成。每轮修复后更新状态与复验基线；第一轮、第二轮实现完成于 2026-11-15，均通过代码复核，运行验收后置。A07 的 Passkey-only 无因子绑定 UI 留阶段 3。

### 第一轮：安全核心（8 项，已实现待验收）

| 编号 | 问题 | 性质 | 状态 |
|---|---|---|---|
| A01 | 设备码未绑定兑换客户端 | 协议缺陷 | 已通过代码复核，运行验收后置（第一轮） |
| A02 | 强制 MFA 无可用因子直接放行 | 认证缺陷 | 已通过代码复核，运行验收后置（第一轮） |
| A05 | 同意提交绕过 `prompt=login` / `max_age` | 协议缺陷，违反《OIDC安全边界》§7 | 已通过代码复核，运行验收后置（第一轮） |
| A08 | 重认证保留旧会话及令牌 | 会话缺陷，违反已确认决策 P3 | 已通过代码复核，运行验收后置（第一轮） |
| A13 | 交互授权请求未可靠一次性消费 | 协议缺陷，违反 §7.4 | 已通过代码复核，运行验收后置（第一轮） |
| A19 | 邮箱验证状态未绑定具体邮箱 | 身份 claim 缺陷 | 已通过代码复核，运行验收后置（第一轮） |
| A06 | UserInfo 未检查客户端当前是否仍允许 `openid` | 协议缺陷（A06 子项） | 已通过代码复核，运行验收后置（第一轮） |
| A24 | 登录挑战期限会被读取续期 | 有效期语义 | 已通过代码复核，运行验收后置（第一轮，绝对 5 分钟） |

### 第二轮：协议与管理正确性（8 项，已实现待代码复核记录）

| 编号 | 问题 | 性质 | 状态 |
|---|---|---|---|
| A04 | 最后管理员保护可被组成员修改绕过 | 管理不变量缺陷（组路径与并发） | 已通过代码复核：组/角色/状态变更统一加 advisory lock 与事务（第二轮） |
| A07 | Passkey-only 强制 MFA 无法完成登录 | 功能阻断 | 后端判定已通过代码复核；Passkey-only 无因子绑定 UI 留阶段 3 |
| A09 | 同秒重认证可能被误判 | 时序边界 | 已通过代码复核：改为 sid 变化判定，保留请求创建时 sid（第二轮） |
| A11 | 登录回跳地址可经控制字符跳出本站 | 开放重定向边界 | 已通过代码复核：前端同源解析并拒绝控制字符（第二轮） |
| A14 | 无 hint 的 GET 注销可绕过确认 | 违反已确认决策 G | 已通过代码复核：GET 只展示确认，POST + 会话绑定令牌才执行（第二轮） |
| A15 | 非当前会话的注销 hint 清除当前 Cookie | 会话正确性 | 已通过代码复核：hint 不匹配时不清当前 Cookie，转为确认（第二轮） |
| A18 | 错误的令牌类型提示导致撤销假成功 | 协议缺陷（RFC 7009） | 已通过代码复核：hint 只影响查找顺序，未命中查另一类（第二轮） |
| A21 | 停用资源后客户端普通停用受阻 | 管理流程阻断 | 已通过代码复核：停用客户端时允许保留已绑定的停用资源（第二轮） |

附带项已并入第一轮：A06 的 UserInfo 检查（客户端当前是否仍允许 `openid`）与 A24（登录挑战绝对 5 分钟）已实现，待验收。

### 留档：开发阶段不修，带修复门槛

| 编号 | 问题 | 状态 | 修复门槛 |
|---|---|---|---|
| A03 | 初始化邮件测试在初始化后仍可匿名访问 | 留档 | 任何非 loopback 监听、反向代理暴露或阶段 3 演示前 |
| A06 | 客户端缩权未贯穿已签发令牌（UserInfo 子项已修复） | 留档（语义已定） | 阶段 4 资源与权限收紧前；按“缩权即撤销受影响 refresh 族，refresh 重查当前上限”实现 |
| A10 | 并行授权请求相互覆盖浏览器 nonce | 留档（已知限制） | 阶段 3 门户前 |
| A12 | native 回环回调使用了注册端口 | 留档 | 首个 native 客户端验收前 |
| A16 | 并发刷新未统一执行重用宽限 | 留档（已知偏差） | 阶段 4 / 多实例前 |
| A17 | 过期 ID Token hint 导致退出失败 | 留档 | 接入真实 RP 或阶段 8 前 |
| A20 | 待邀请账号直接启用后无法设置初始密码 | 留档 | 阶段 3 密码重置上线前 |
| A22 | 注册路径丢失原 OIDC 上下文 | 留档 | 阶段 3 |
| A23 | 错误设备码一直显示加载 | 留档 | 阶段 3 前端批次（可随时修） |
| R02 | 离线同意的资源粒度 | 留档（语义已确认） | 阶段 2 维持客户端级；阶段 4 引入资源级 |

A24 已并入第一轮，不再留在本表；其语义仍按“绝对 5 分钟”执行。

### 单独设计项

| 编号 | 问题 | 状态 | 修复门槛 |
|---|---|---|---|
| R01 | 授权码重放撤族与令牌插入存在竞态 | 待方案 | 阶段 4 前；需要事务边界或持久化族撤销状态，不并入 A13 |

### 已确认的语义决定

1. **A06**：管理端缩权/停用即撤销受影响的 refresh 族；refresh 时重查当前客户端允许的 scope/resource，不满足则撤族拒绝。
2. **R02**：阶段 2 维持客户端级离线同意（`offline_access` 一行、`ResourceId` 为空）；阶段 4 引入资源级。
3. **A24**：登录挑战有效期为绝对 5 分钟，从创建时刻计算，不滑动续期。
4. **A02**：要求 MFA 但无可用因子时拒绝登录并审计；管理端设置 `MfaRequired` 时校验全局至少启用一种因子。
5. **A07**：第二轮先做后端判定（Passkey 断言满足 MFA 时直接完成登录）；密码 + Passkey-only 的二阶段选择留到阶段 3 账户安全页。

## P1：认证、授权和管理边界

### A01 设备码未绑定兑换客户端

- **触发**：为设备客户端 A 申请设备码，用户批准 A；随后以设备客户端 B 的 `client_id` 兑换 A 的设备码。设备客户端为公开客户端，可通过 A 的标识发起设备授权取得该码。
- **影响**：兑换未比较设备码所属客户端，签发时组合 B 的客户端身份与 A 的用户、资源和 scope；用户同意的客户端与实际获令牌的客户端不一致，并可能突破 B 的授权上限。
- **证据**：[DeviceCodeGrantHandler.cs](../src/Mc609.IdP/Services/Grants/DeviceCodeGrantHandler.cs#L30)、[DeviceCodeStore.cs](../src/Mc609.IdP/Stores/DeviceCodeStore.cs#L211)、[TokenIssuer.cs](../src/Mc609.IdP/Services/TokenIssuer.cs#L305)。
- **建议方向**：轮询和原子消费均校验客户端绑定，在状态变化前拒绝不匹配的客户端，并在签发处保持不变量。

### A02 用户强制 MFA 时无可用因子会直接放行

- **触发**：全局 MFA 为 `optional` 或 `disabled`，TOTP 和 Passkey 均关闭，同时某个用户设置 `MfaRequired=true`；使用正确密码登录。
- **影响**：设置校验只禁止全局 `required` 时关闭所有因子。用户级要求仍生效，但登录服务仅记录不可用事件后签发会话，形成密码单因素登录。
- **证据**：[SecuritySettingsValidation.cs](../src/Mc609.Management/Infrastructure/SecuritySettingsValidation.cs#L29)、[MfaPolicy.cs](../src/Mc609.IdP/Services/MfaPolicy.cs#L9)、[LoginService.cs](../src/Mc609.IdP/Services/LoginService.cs#L140)。
- **建议方向**：强制 MFA 无法满足时拒绝认证；配置变更同时考虑用户级要求。

### A03 初始化邮件测试在初始化后仍可匿名访问

- **触发**：平台初始化完成后，匿名调用 `/api/setup/test-email`，提交合法收件人及自选 SMTP 主机和端口，附上任意自定义请求头。
- **影响**：服务端连接请求指定的 TCP/SMTP 目标并回显连接或协议错误，可用于从部署主机探测其可达服务及滥用邮件发送；该端点没有独立限流。可利用范围取决于接口的网络可达性。
- **证据**：[SetupEndpoints.cs](../src/Mc609.Management/Endpoints/SetupEndpoints.cs#L19)、[RequestGuardMiddleware.cs](../src/Mc609.Host/Infrastructure/RequestGuardMiddleware.cs#L27)、[SmtpEmailSender.cs](../src/Mc609.Platform/Email/SmtpEmailSender.cs#L40)。
- **建议方向**：初始化完成后关闭匿名测试写接口，后续使用受权限保护的邮件测试入口。

### A04 最后管理员保护可被组成员修改绕过

- **触发**：唯一启用管理员仅通过组继承 `platform-admin`，调用独立用户组接口将自己的组清空。
- **影响**：该路径未检查最后管理员；下一次计算权限时不再存在启用管理员。另一个条件风险是两个管理员并发移除各自角色，分别通过先读检查，最终可能同时失去管理员身份。
- **证据**：[UsersEndpoints.cs](../src/Mc609.Management/Endpoints/UsersEndpoints.cs#L31)、[UserAdminService.cs](../src/Mc609.IdP/Services/UserAdminService.cs#L316)、[RoleService.cs](../src/Mc609.IdP/Services/RoleService.cs#L281)。
- **建议方向**：统一覆盖角色、组成员和用户状态变更的最后管理员检查，将检查和修改放入受共同锁保护的事务。

### A05 同意提交可绕过 `prompt=login` 和 `max_age`

- **触发**：已有旧会话时发起需要重认证的授权请求，保留 `request_id`，跳过登录页直接向同意接口提交批准，再访问继续授权地址。
- **影响**：同意接口验证用户、请求状态及浏览器 nonce，但不校验是否已完成重认证；`approved` 分支在重认证检查之前直接发码。RP 要求的新鲜认证未实际发生。
- **证据**：[ConsentEndpoints.cs](../src/Mc609.Management/Endpoints/ConsentEndpoints.cs#L107)、[AuthorizeService.cs](../src/Mc609.IdP/Services/AuthorizeService.cs#L123)。
- **建议方向**：在同意决策及所有发码路径共享重认证前置校验，不能把批准状态当成认证完成。

### A06 客户端缩权未贯穿现有授权的签发与使用

- **触发**：签发 refresh token 后，管理员移除客户端的 scope、resource、离线访问权限或停用资源，客户端继续刷新。
- **影响**：刷新只约束原 scope 的子集和 resource 不变，不重查当前授权上限；被移除的权限可继续签发到 refresh token 的绝对期限。授权码和设备码兑换也未完整重查当前上限；UserInfo 不检查客户端当前是否仍允许 `openid`。
- **证据**：[RefreshTokenGrantHandler.cs](../src/Mc609.IdP/Services/Grants/RefreshTokenGrantHandler.cs#L69)、[ClientAdminService.cs](../src/Mc609.IdP/Services/ClientAdminService.cs#L199)、[UserInfoEndpoint.cs](../src/Mc609.IdP/Endpoints/UserInfoEndpoint.cs#L44)。
- **建议方向**：明确缩权时已签发令牌的处置，并在 code、device、refresh 签发与 UserInfo 使用路径统一检查当前允许范围。

## P2：登录、授权和会话交接

### A07 Passkey-only 强制 MFA 无法完成登录

- **触发与影响**：仅绑定 Passkey 的用户要求 MFA，且策略允许 Passkey 满足 MFA。Passkey 断言成功后仍进入依据“是否拥有因子”的 MFA challenge；当前二阶段接口和登录页只提供 TOTP，用户无法完成登录。仅启用 Passkey 时，未绑定因子的用户也无法通过当前登录页完成 TOTP 绑定。
- **证据**：[PasskeyService.cs](../src/Mc609.IdP/Services/PasskeyService.cs#L269)、[LoginService.cs](../src/Mc609.IdP/Services/LoginService.cs#L114)、[LoginPage.tsx](../web/src/pages/auth/LoginPage.tsx#L246)。
- **建议方向**：判定本次断言实际满足的认证要求，并提供与配置一致的登录及绑定流程。

### A08 重认证保留旧会话及令牌

- **触发与影响**：浏览器已有 sid A，通过 `prompt=login` 或 `max_age` 重认证得到 sid B 后，退出 B；登录成功只创建新 sid 并覆盖 Cookie，A 与 A 的 refresh token 未被撤销，违反同浏览器交互认证后撤销旧会话的已确认约束。
- **证据**：[SessionIssuer.cs](../src/Mc609.IdP/Services/SessionIssuer.cs#L27)、[AuthEndpoints.cs](../src/Mc609.Management/Endpoints/AuthEndpoints.cs#L62)、[RefreshTokenGrantHandler.cs](../src/Mc609.IdP/Services/Grants/RefreshTokenGrantHandler.cs#L64)。
- **建议方向**：交互重认证成功时撤销该浏览器旧 sid 及派生凭据，同时保留其他设备的会话。

### A09 同秒重认证可能被误判

- **触发与影响**：授权请求和新认证在同一 Unix 秒内完成；会话认证时间被截成整数秒，再与含亚秒的请求创建时间严格比较，可能误判为未重认证并再次跳登录。
- **证据**：[SessionAuthenticationHandler.cs](../src/Mc609.Host/Infrastructure/SessionAuthenticationHandler.cs#L86)、[AuthorizeSessionReader.cs](../src/Mc609.IdP/Services/AuthorizeSessionReader.cs#L35)、[AuthorizeService.cs](../src/Mc609.IdP/Services/AuthorizeService.cs#L429)。
- **建议方向**：用新 sid 或明确的重认证完成状态绑定请求，避免不同精度的时间比较。

### A10 并行授权请求相互覆盖浏览器 nonce

- **触发与影响**：标签 A 等待登录或同意时，标签 B 发起另一应用的授权；每次新请求写入同名 Cookie，B 覆盖 A，A 继续时浏览器校验失败。
- **证据**：[AuthorizationRequestCookie.cs](../src/Mc609.IdP/Security/AuthorizationRequestCookie.cs#L14)、[AuthorizeService.cs](../src/Mc609.IdP/Services/AuthorizeService.cs#L238)。
- **建议方向**：允许同一浏览器同时关联多个未完成请求，完成一个请求不影响其他请求。

### A11 登录回跳地址可通过控制字符跳出本站

- **触发与影响**：例如 `returnUrl=%2F%09%2Fexample.invalid` 解码后通过字符串前缀检查，URL 解析移除制表符后会被视为以 `//` 开头的外部地址，登录完成后跳出本站。此项依 URL 标准和代码静态推导，未在浏览器复现。
- **证据**：[LoginPage.tsx](../web/src/pages/auth/LoginPage.tsx#L336)、[WHATWG URL Standard](https://url.spec.whatwg.org/#concept-basic-url-parser)。
- **建议方向**：拒绝控制字符，并使用 URL 解析结果校验同源。

### A12 native 回环回调使用了注册端口

- **触发与影响**：native 客户端注册 `http://127.0.0.1:4000/callback`，实际监听临时端口并在请求中传入该端口。匹配器允许端口变化，但校验后保存注册 URI，导致回跳错误端口；客户端使用实际 URI 兑换也会失败。
- **证据**：[AuthorizeRequestValidator.cs](../src/Mc609.IdP/Services/AuthorizeRequestValidator.cs#L70)、[AuthorizationCodeGrantHandler.cs](../src/Mc609.IdP/Services/Grants/AuthorizationCodeGrantHandler.cs#L59)。
- **建议方向**：注册 URI 仅用于验证，通过后绑定实际请求 URI；回环例外只放宽端口。

### A13 交互授权请求未可靠一次性消费

- **触发与影响**：已有同意、登录后自动发码时，请求仍是 `pending`，而消费操作只接受 `approved`；此外先插入授权码、后尝试消费并忽略返回值。持有原 nonce 的重复请求或并发继续请求可能从一个交互请求取得多个授权码。
- **证据**：[AuthorizeService.cs](../src/Mc609.IdP/Services/AuthorizeService.cs#L385)、[AuthorizationRequestStore.cs](../src/Mc609.IdP/Stores/AuthorizationRequestStore.cs#L143)。
- **建议方向**：在同一事务中抢占合法请求并插码，必须检查消费结果。

### A14 无 hint 的 GET 注销可绕过确认

- **触发与影响**：跨站顶层导航至 `/connect/endsession?confirm=1` 时，Lax Cookie 可随请求发送；服务只检查字符串值，直接撤销会话及关联令牌。
- **证据**：[EndSessionEndpoint.cs](../src/Mc609.IdP/Endpoints/EndSessionEndpoint.cs#L116)。
- **建议方向**：GET 展示确认，确认操作使用与浏览器绑定的一次性状态和 POST。

### A15 非当前会话的注销 hint 清除当前 Cookie

- **触发与影响**：用户打开携带其他用户有效 ID Token 的注销链接，服务撤销 hint 中的 sid，却无条件清除当前浏览器 Cookie；当前用户真实服务端会话和 refresh token 留存。
- **证据**：[EndSessionEndpoint.cs](../src/Mc609.IdP/Endpoints/EndSessionEndpoint.cs#L73)、[RP-Initiated Logout §2](https://openid.net/specs/openid-connect-rpinitiated-1_0.html#RPLogout)。
- **建议方向**：检查 hint 与当前用户及会话的关系；不匹配时要求确认。

### A16 并发刷新未统一执行重用宽限

- **触发与影响**：两个请求同时读取未使用的 refresh token，一个轮换成功，另一个轮换失败后直接撤销令牌族，没有应用已确认的 10 秒宽限；成功请求返回的新 refresh token 可能立即失效。
- **证据**：[RefreshTokenGrantHandler.cs](../src/Mc609.IdP/Services/Grants/RefreshTokenGrantHandler.cs#L49)、[RefreshTokenGrantHandler.cs](../src/Mc609.IdP/Services/Grants/RefreshTokenGrantHandler.cs#L117)、[RefreshTokenStore.cs](../src/Mc609.IdP/Stores/RefreshTokenStore.cs#L107)。
- **建议方向**：竞争失败分支也基于实际使用时间执行相同宽限规则。

### A17 超过五分钟的过期 ID Token hint 导致退出失败

- **触发与影响**：RP 使用超过 `exp+5min` 的原 ID Token 退出，即使关联 sid 仍有效，IdP 也直接返回错误；IdP 会话及 refresh token 可能继续有效。
- **证据**：[SigningKeyService.cs](../src/Mc609.IdP/Services/SigningKeyService.cs#L174)、[EndSessionEndpoint.cs](../src/Mc609.IdP/Endpoints/EndSessionEndpoint.cs#L45)、[RP-Initiated Logout §2](https://openid.net/specs/openid-connect-rpinitiated-1_0.html#RPLogout)。
- **建议方向**：区分 hint 的签名与会话关联校验和常规登录令牌的有效期判定；必要时回退到确认。

### A18 错误的令牌类型提示使撤销返回成功但未撤销

- **触发与影响**：提交有效 refresh token，并设置 `token_type_hint=access_token`；端点只查 access 表，返回 200，而 refresh token 仍可使用。反向情况相同；未知 hint 也被直接拒绝。
- **证据**：[RevocationEndpoint.cs](../src/Mc609.IdP/Endpoints/RevocationEndpoint.cs#L65)、[RFC 7009 §2.1](https://www.rfc-editor.org/rfc/rfc7009.html#section-2.1)。
- **建议方向**：hint 只影响查找顺序；未命中时查找其他支持的类型，忽略未知 hint。

## P2：账号与管理流程

### A19 邮箱验证状态未绑定具体邮箱

- **触发 A**：管理员将已验证邮箱 A 改成 B，旧 `EmailVerifiedAt` 保留，UserInfo 和 ID Token 把 B 标为已验证。
- **触发 B**：待验证注册账号的邮箱从 A 改成 B 后，A 的旧验证链接仍可激活账号并标记当前 B 已验证。
- **证据**：[UserAdminService.cs](../src/Mc609.IdP/Services/UserAdminService.cs#L98)、[RegistrationService.cs](../src/Mc609.IdP/Services/RegistrationService.cs#L108)、[UserInfoEndpoint.cs](../src/Mc609.IdP/Endpoints/UserInfoEndpoint.cs#L77)。
- **建议方向**：邮箱实质变更时清除验证状态、作废旧令牌，并在消费验证令牌时核对其目标邮箱。

### A20 待邀请账号直接启用后无法设置初始密码

- **触发与影响**：新建待激活账号时没有密码，详情页允许直接启用；改为 active 后原邀请不能接受，也不能重发。当前已实现功能没有密码重置入口，常规恢复需删除重建。
- **证据**：[UserAdminService.cs](../src/Mc609.IdP/Services/UserAdminService.cs#L48)、[UserDetailPage.tsx](../web/src/pages/admin/UserDetailPage.tsx#L152)、[UserAdminService.cs](../src/Mc609.IdP/Services/UserAdminService.cs#L182)、[InvitationService.cs](../src/Mc609.IdP/Services/InvitationService.cs#L104)。
- **建议方向**：限制未完成激活的状态转换，处理 pending 经 disabled 再启用的同类路径。

### A21 停用资源后客户端普通停用操作受阻

- **触发与影响**：资源被客户端引用后停用；编辑该客户端并关闭启用开关时，原有资源绑定仍随表单提交，更新校验先拒绝停用资源，无法执行客户端停用及令牌撤销。可先解绑资源，但这改变了原配置。
- **证据**：[ClientAdminService.cs](../src/Mc609.IdP/Services/ClientAdminService.cs#L180)、[ClientAdminService.cs](../src/Mc609.IdP/Services/ClientAdminService.cs#L349)、[ClientBasicsCard.tsx](../web/src/components/admin/clients/ClientBasicsCard.tsx#L37)。
- **建议方向**：允许保留已有停用资源绑定以完成客户端停用，或提供独立的客户端状态操作。

## 较低优先级的交互问题

### A22 注册路径丢失原 OIDC 上下文

- **触发与影响**：在 OIDC 登录页点击注册时，导航到 `/register` 丢失 `returnUrl`；注册及邮箱验证后返回普通登录页，不能继续原应用的授权。授权请求本身也有过期时间，恢复方式需考虑过期场景。
- **证据**：[LoginPage.tsx](../web/src/pages/auth/LoginPage.tsx#L236)、[RegisterPage.tsx](../web/src/pages/auth/RegisterPage.tsx#L83)、[VerifyEmailPage.tsx](../web/src/pages/auth/VerifyEmailPage.tsx#L51)。
- **建议方向**：明确注册完成后恢复或重新发起授权的交互方式，并保留经过校验的上下文。

### A23 错误设备码一直显示加载

- **触发与影响**：设备详情请求失败且没有数据时，`!details.data` 先使页面返回加载状态，之后的错误页分支无法到达。
- **证据**：[DevicePage.tsx](../web/src/pages/device/DevicePage.tsx#L136)。
- **建议方向**：先处理错误，再处理加载及数据缺失。

### A24 登录挑战的五分钟期限会被读取续期

- **触发与影响**：每次读取登录挑战都会重设五分钟缓存期限；持续请求可长时间保留密码已验证的中间态。文档描述为五分钟过期，但未明确是否允许滑动续期。
- **证据**：[LoginChallengeStore.cs](../src/Mc609.IdP/Services/LoginChallengeStore.cs#L35)、[阶段1验收](阶段1-验收.md)。
- **建议方向**：确认有效期语义；若要求绝对期限，按创建时间设置固定截止点。

## 条件风险与待确认语义

### R01 授权码重放撤族与令牌插入存在竞态

授权码兑换先独立提交 `used_at`，随后签发令牌；并行重放可能在首次请求插入令牌之前完成按族撤销。撤销操作只更新已有令牌行，没有持久化的族撤销状态，随后插入的令牌可能仍有效。该交错可由代码推导，但未动态复现。

证据：[AuthorizationCodeGrantHandler.cs](../src/Mc609.IdP/Services/Grants/AuthorizationCodeGrantHandler.cs#L81)、[AuthorizationCodeStore.cs](../src/Mc609.IdP/Stores/AuthorizationCodeStore.cs#L84)、[TokenRevocationStore.cs](../src/Mc609.IdP/Stores/TokenRevocationStore.cs#L60)。建议研究族撤销状态与同一事务或共同锁下的签发条件，不能仅调整两个更新的先后顺序。

### R02 离线同意的资源粒度需要产品确认

当前离线同意按用户和客户端查询，写入时 resource 为空；拒绝离线访问会撤销该用户和客户端下所有 refresh token。安全边界中部分措辞是“该客户端/资源”，因此需确认是客户端级同意还是资源级同意。若要求资源级，当前行为可能跨资源复用同意或连带撤销；在语义明确之前不作为确定缺陷。

证据：[ConsentService.cs](../src/Mc609.IdP/Services/ConsentService.cs#L21)、[ConsentEndpoints.cs](../src/Mc609.Management/Endpoints/ConsentEndpoints.cs#L165)、[OIDC安全边界](OIDC安全边界.md)。

## 建议处理顺序与验收

按已确认分档执行：第一轮为 A01、A02、A05、A08、A13、A19，并附带 A06 的 UserInfo 子项与 A24；第二轮为 A04、A07、A09、A11、A14、A15、A18、A21。第一轮与第二轮均已实现并通过代码复核，运行验收后置；A07 的 Passkey-only 无因子绑定 UI 留阶段 3。A03、A06 的旧令牌处置、A10、A12、A16、A17、A20、A22、A23、R02 按上表门槛留档；R01 单独设计方案。本文不构成对留档项或 R01 的实施方案确认。

项目不编写自动化测试。修复阶段应在本机可运行的模拟环境中，提供操作步骤供项目负责人验收；每个问题至少覆盖上述触发条件及相应正常流程。并发问题需要专门的可观察验收步骤，不能把本次静态审计当作运行验证。

不将阶段 2 已接受的单实例、Bearer 令牌及未实现的后续阶段能力列为缺陷；不将 `users.write` / `groups.write` 可分配角色单独定性为越权，因为现有阶段 2 文档明确将相关接口交由这些权限控制。
