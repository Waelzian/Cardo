# 身份认证与 OIDC 审计

> **2026-11-21 项目重构**：阶段 0–5 文档与旧网关文档已迁至 `D:\tmp\mc609-legacy-2026-11-21\docs`。本文中的阶段链接与「证据」代码路径指向旧 Host/Management/IdP，已不可达，仅作审计记录；IdP 核心决策与审计结论仍适用于保留在 `Cardo.Identity` 的代码。新架构以 [控制面板-方案](控制面板-方案.md) 与 ADR-0011–0020 为准。
>
> **2026-11-27 全项目审计**：本轮新增的 IdP 会话、APISIX 管理面与网关能力问题见 [全项目审计-2026-11-27](全项目审计-2026-11-27.md)。本文保留 2026-11-17 基线的历史记录，不再追加新问题。

> 审计日期：2026-11-15（第一、二轮）、2026-11-17（第三轮）；代码基线：第一、二轮 `71c70d9`，第三轮 `0698247`。本文合并三轮审计结果，是 2026-11-17 基线的历史问题记录；2026-11-27 起的全项目审计问题在[全项目审计-2026-11-27](全项目审计-2026-11-27.md)维护，本文不再追加新问题。
>
> 审计方法：阅读代码、项目方案和协议资料，追踪调用链；未运行应用、动态复现或编写测试。除另行标注外，以下触发过程是基于代码的静态推导，不代表已在运行环境复现。各问题状态见《分档与处理状态》一节，后续代码变化须重新核实。

## 范围与判断标准

覆盖当前已实现的阶段 0–3：初始化、用户与组、角色与权限、密码登录、MFA、Passkey、会话、OIDC 发现、授权与同意、令牌、设备流、UserInfo、撤销、注销、用户门户、账户 API 与账户 Bearer 认证，以及相关前端与示例交互。重点检查 IdP 登录、OIDC 状态交接与浏览器会话模型。未对未来阶段的未实现功能作缺陷判定。

依据包括[统一身份认证与网关](统一身份认证与网关.md)、[阶段2方案](阶段2-方案.md)、[OIDC安全边界](OIDC安全边界.md)及相关协议标准。P1 表示需要优先处理的认证、授权或管理可用性问题；P2 表示重要功能、协议或安全边界缺陷；P3 表示较低优先级的问题或文档不一致。优先级是本次审计判断，不是已确认的实施方案。

## 分档与处理状态

> 2026-11-15 项目负责人确认第一、二轮分档；2026-11-17 确认第三轮 P0/P1 全部纳入阶段 4 前必修，并确认多账号同时登录的三项决策（见下）。状态只在本文件维护；“留档”不等于关闭，达到修复门槛前必须完成。每轮修复后更新状态与复验基线；第一轮、第二轮实现完成于 2026-11-15，均通过代码复核，运行验收后置；第三轮第一批、第二批、第三批、第四批（B10/B12，含 P3 修订）完成于 2026-11-17，均已通过本机验证或方案确认，待项目负责人验收。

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
| A07 | Passkey-only 强制 MFA 无法完成登录 | 功能阻断 | 后端判定已通过代码复核；密码登录的 Passkey 二阶段仍缺失，并入第三轮 B17 |
| A09 | 同秒重认证可能被误判 | 时序边界 | 已通过代码复核：改为 sid 变化判定，保留请求创建时 sid（第二轮） |
| A11 | 登录回跳地址可经控制字符跳出本站 | 开放重定向边界 | 已通过代码复核：前端同源解析并拒绝控制字符（第二轮） |
| A14 | 无 hint 的 GET 注销可绕过确认 | 违反已确认决策 G | 已通过代码复核：GET 只展示确认，POST + 会话绑定令牌才执行（第二轮） |
| A15 | 非当前会话的注销 hint 清除当前 Cookie | 会话正确性 | 已通过代码复核：hint 不匹配时不清当前 Cookie，转为确认（第二轮） |
| A18 | 错误的令牌类型提示导致撤销假成功 | 协议缺陷（RFC 7009） | 已通过代码复核：hint 只影响查找顺序，未命中查另一类（第二轮） |
| A21 | 停用资源后客户端普通停用受阻 | 管理流程阻断 | 已通过代码复核：停用客户端时允许保留已绑定的停用资源（第二轮） |

附带项已并入第一轮：A06 的 UserInfo 检查（客户端当前是否仍允许 `openid`）与 A24（登录挑战绝对 5 分钟）已实现，待验收。

### 第三轮：阶段 3（2026-11-17，P0/P1 已确认纳入阶段 4 前必修）

第三轮覆盖阶段 3 新增的账户 API、门户与账户 Bearer，同时复核阶段 0–2 的遗留项。B 编号为本轮新增；A/R 编号沿用前两轮。状态为“待处理”的问题尚未实施；第一批 B01、B02、B03、B07（含 B27）、B09，第二批 B04、B05、B06，第三批 B08、B11，以及第四批 B10、B12 已于 2026-11-17 完成，操作步骤见[第三轮审计修复验收](第三轮审计修复验收.md)，多账号方案见[多账号同时登录方案](多账号同时登录方案.md)。

| 编号 | 问题 | 分档 | 状态 |
|---|---|---|---|
| B01 | 账户 API 未校验 access token 的 audience | P0 | 已实现并通过本机验证（第一批，2026-11-17），待项目负责人验收 |
| B02 | 未信任反向代理，Cookie、审计 IP、限流失真 | P0 | 已实现并通过本机验证（第一批，2026-11-17），待项目负责人验收 |
| B03 | 全站缺少安全响应头 | P0 | 已实现并通过本机验证（第一批，2026-11-17），待项目负责人验收 |
| B07 | 初始化端点初始化后仍匿名开放 | P0 | 已实现并通过本机验证（第一批，2026-11-17），待项目负责人验收 |
| B04 | 令牌签发“先消费、后签发”跨事务，含 R01 竞态 | P1 | 已实现并通过本机验证（第二批，2026-11-17），待项目负责人验收 |
| B05 | 并发刷新仍会误杀令牌族（A16） | P1 | 已实现并通过本机验证（第二批，2026-11-17），待项目负责人验收 |
| B06 | 管理端缩权不影响已签发令牌（A06） | P1 | 已实现并通过本机验证（第二批，2026-11-17），待项目负责人验收 |
| B08 | 登录与邮箱输入缺少长度上限 | P1 | 已实现并通过本机验证（第三批，2026-11-17），待项目负责人验收 |
| B09 | 限流顺序与键位不合理 | P1 | 已实现并通过本机验证（第一批，2026-11-17），待项目负责人验收 |
| B10 | 多账号同时登录的会话层阻塞 | P1 | 已实现并通过本机验证（第四批，2026-11-17），待项目负责人验收 |
| B11 | opaque token 与资源服务器契约存在空白 | P1 | 已按阶段 4 前置方案实现并通过本机验收（2026-11-18），见[阶段4-前置验收](阶段4-前置验收.md)；网关运行时待阶段 4 主体 |
| B12 | 授权请求 nonce Cookie 仍是单值（A10） | P1 | 已实现并通过本机验证（第四批，2026-11-17），待项目负责人验收 |
| B13–B44 | 健壮性、数据增长、运维与交互问题 | P2 | 待处理（见第三轮明细） |
| S01–S05 | 文件规模、端点越界、文档与告警 | P3 | S01–S03 待处理；S04、S05 已处理（2026-11-17） |

### 多账号同时登录：已确认决策（2026-11-17）

1. 第三轮全部 P0/P1 纳入阶段 4 前必修，未完成不进入网关接入。
2. 切换到持有 `platform.admin` 权限的账号必须重新认证（密码或 Passkey）；普通账号可直接切换。
3. 非活动账号的会话按各自空闲时间过期，不随活跃账号续期。
4. P3 已于 2026-11-17 在[多账号同时登录方案](多账号同时登录方案.md)中确认修订：交互重认证只撤销同浏览器中同账号的旧会话，保留其他账号的会话。
5. B10 首期范围与 `prompt=select_account` 已确认：实现账号 jar、切换/移除/退出接口、账号选择页与并行 nonce 映射；详见[多账号同时登录方案](多账号同时登录方案.md)。

### 遗留项：修复门槛与第三轮归并

| 编号 | 问题 | 状态 | 修复门槛 |
|---|---|---|---|
| A03 | 初始化邮件测试在初始化后仍可匿名访问 | 并入第三轮 B07；门槛已过 | 阶段 4 前 |
| A06 | 客户端缩权未贯穿已签发令牌（UserInfo 子项已修复） | 部分修复；其余并入第三轮 B06 | 阶段 4 资源与权限收紧前；按“缩权即撤销受影响 refresh 族，refresh 重查当前上限”实现 |
| A10 | 并行授权请求相互覆盖浏览器 nonce | 并入第三轮 B12；门槛已过 | 阶段 4 前 |
| A12 | native 回环回调使用了注册端口 | 留档 | 首个 native 客户端验收前 |
| A16 | 并发刷新未统一执行重用宽限 | 并入第三轮 B05 | 阶段 4 / 多实例前 |
| A17 | 过期 ID Token hint 导致退出失败 | 留档 | 接入真实 RP 或阶段 8 前 |
| A20 | 待邀请账号直接启用后无法设置初始密码 | 并入第三轮 B15 | 阶段 4 前 |
| A22 | 注册路径丢失原 OIDC 上下文 | 并入第三轮 B38；门槛已过 | 阶段 4 前 |
| A23 | 错误设备码一直显示加载 | 并入第三轮 B16；门槛已过 | 阶段 4 前 |
| R02 | 离线同意的资源粒度 | 留档（语义已确认） | 阶段 2 维持客户端级；阶段 4 引入资源级 |

A24 已并入第一轮，不再留在本表；其语义仍按“绝对 5 分钟”执行。

### 单独设计项

| 编号 | 问题 | 状态 | 修复门槛 |
|---|---|---|---|
| R01 | 授权码重放撤族与令牌插入存在竞态 | 已随 B04 处理（第二批，2026-11-17），待项目负责人验收 | 阶段 4 前；事务边界已覆盖，不并入 A13 |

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

## 第三轮：阶段 3 审计发现（2026-11-17）

> 代码基线 `0698247`；工作树干净。以下为静态推导，未运行应用复现。P0/P1 已由项目负责人确认纳入阶段 4 前必修。

### P0：安全边界与阶段 4 阻断项

#### B01 账户 API 未校验 access token 的 audience

- **触发**：客户端以 `scope=openid profile:write orders.read&resource=urn:mc609:resource:orders` 发起授权，得到 `aud=orders` 的 opaque token；随后携带它调用 `PUT /api/account/profile`。
- **影响**：端点只检查 `profile:write`，请求被接受。业务资源令牌可读取或修改用户账户资料，违反《OIDC安全边界》§6.2「账户 API 严格要求 `aud=issuer`」。
- **证据**：[AccountBearerAuthenticationHandler.cs](../src/Mc609.Host/Infrastructure/AccountBearerAuthenticationHandler.cs#L52)。
- **方向**：Bearer handler 注入 `OidcIssuerAccessor`，要求 `record.ResourceIdentifier` 等于平台 issuer；补一条“业务资源 token 调用账户 API 必须 401”的验收。

#### B02 未信任反向代理，Cookie、审计 IP 与限流失真

- **触发**：阶段 4 Caddy 终止 TLS 后，应用收到的是 HTTP 与 `127.0.0.1`。
- **影响**：会话 Cookie 与授权请求 Cookie 不带 `Secure`；所有审计/会话 IP 变成代理地址；登录、MFA、OIDC 限流退化为全平台共用一个桶，单个来源即可让全站登录 429；登录挑战的 IP 绑定失效。
- **证据**：[SessionCookie.cs](../src/Mc609.IdP/Security/SessionCookie.cs#L26)、[AuthorizationRequestCookie.cs](../src/Mc609.IdP/Security/AuthorizationRequestCookie.cs#L45)、[RateLimiting.cs](../src/Mc609.Host/Infrastructure/RateLimiting.cs#L73)、[RequestContextExtensions.cs](../src/Mc609.Management/Infrastructure/RequestContextExtensions.cs#L16)；`Program.cs` 未配置 `UseForwardedHeaders`。
- **方向**：仅信任 Caddy 的已知代理/网段，启用 `X-Forwarded-For` 与 `X-Forwarded-Proto`，限制转发跳数；由 Caddy 覆盖外部传入的转发头；随后以 `Request.IsHttps` 与真实客户端 IP 作为 Cookie、审计和限流依据。

#### B03 全站缺少安全响应头

- **影响**：违反《OIDC安全边界》§3 与阶段 2 负面验收第 18 项；登录、同意、设备激活、门户与管理台可被 iframe 嵌套；授权码、邀请与邮箱验证 token 出现在 URL 时缺少 `Referrer-Policy` 保护。
- **证据**：`Program.cs` 管线与全仓库均无 `X-Frame-Options`、CSP、`X-Content-Type-Options`、`Referrer-Policy` 等响应头。
- **方向**：增加统一安全头中间件，至少包含 `X-Frame-Options: DENY`、`Content-Security-Policy: frame-ancestors 'none'`、`X-Content-Type-Options: nosniff`、`Referrer-Policy: no-referrer`、`Permissions-Policy`；SPA 完整 CSP 可先 report-only；HSTS 由 Caddy 负责。

#### B07 初始化端点初始化后仍匿名开放

- **触发**：平台初始化完成后，匿名调用 `/api/setup/test-email`、`/api/setup/test-database`、`/api/setup/status`。
- **影响**：`test-email` 接受任意 SMTP 主机/端口并回显异常，可用于内网探测与邮件滥用；`test-database` 与 `status` 泄露数据库版本和连接目标；`complete` 的初始化检查未加锁，两个并发请求可能各建一个管理员（B27）。
- **证据**：[SetupEndpoints.cs](../src/Mc609.Management/Endpoints/SetupEndpoints.cs#L19)、[RequestGuardMiddleware.cs](../src/Mc609.Host/Infrastructure/RequestGuardMiddleware.cs#L35)。
- **方向**：初始化完成后除 `status` 外一律 404/409；`test-email` 改为受权限保护且不回显异常；初始化写入加 advisory lock 或唯一不变量兜底。

### P1：协议正确性与阶段 4 前必修

#### B04 令牌签发是“先消费、后签发”的跨事务流程

- **触发**：授权码兑换、refresh 轮换或设备码消费成功后，签发阶段因数据库抖动、用户刚被停用或密钥环异常失败。
- **影响**：旧凭据已烧、新凭据未交付；客户端重试旧凭据触发重放检测，整个令牌族被撤销，一次瞬时故障放大为强制重登。并行重放授权码时，按族撤销可能发生在首次签发插入令牌之前（R01），撤销落空。
- **证据**：[AuthorizationCodeGrantHandler.cs](../src/Mc609.IdP/Services/Grants/AuthorizationCodeGrantHandler.cs#L81)、[RefreshTokenGrantHandler.cs](../src/Mc609.IdP/Services/Grants/RefreshTokenGrantHandler.cs#L116)、[DeviceCodeGrantHandler.cs](../src/Mc609.IdP/Services/Grants/DeviceCodeGrantHandler.cs#L48)、[TokenIssuer.cs](../src/Mc609.IdP/Services/TokenIssuer.cs#L33)。
- **方向**：把“消费 + 令牌插入 + 族撤销”收进同一个 `NpgsqlTransaction`；或引入持久化 `token_families(revoked_at)`，签发时检查族状态。不能只调整更新顺序。

#### B05 并发刷新仍会误杀令牌族（A16）

- **触发**：两个请求并发刷新同一 refresh token；一个轮换成功，另一个在原子轮换失败分支被无条件撤销族。
- **影响**：SPA 多标签页或网络重试会随机登出用户。
- **证据**：[RefreshTokenGrantHandler.cs](../src/Mc609.IdP/Services/Grants/RefreshTokenGrantHandler.cs#L119)；初次读取时的 10 秒宽限没有应用到竞争失败分支。
- **方向**：失败分支重新读取 `used_at`；在 10 秒宽限内只返回 `invalid_grant`，不撤族。

#### B06 管理端缩权不影响已签发令牌（A06）

- **触发**：移除客户端 scope/resource/offline_access、停用资源或删除 scope 后，旧 refresh token 继续刷新。
- **影响**：被移除的权限仍可签发到 refresh token 的绝对期限；删除 scope 后甚至可继续签发不存在的 scope。违反上一轮已确认的 A06 语义。
- **证据**：[ClientAdminService.cs](../src/Mc609.IdP/Services/ClientAdminService.cs#L217)、[ResourceAdminService.cs](../src/Mc609.IdP/Services/ResourceAdminService.cs#L124)、[ScopeAdminService.cs](../src/Mc609.IdP/Services/ScopeAdminService.cs#L196)、[RefreshTokenGrantHandler.cs](../src/Mc609.IdP/Services/Grants/RefreshTokenGrantHandler.cs#L69)、[UserInfoEndpoint.cs](../src/Mc609.IdP/Endpoints/UserInfoEndpoint.cs#L51)。
- **方向**：缩权/停用资源时撤销受影响的 refresh 族；refresh、code、device 签发前统一重查客户端当前允许的 scope/resource 与同意记录；UserInfo 重查 profile/email/groups。

#### B08 登录与邮箱输入缺少长度上限

- **触发**：提交超过 128 字符的用户名登录；或提交超过 256 字符的邮箱。
- **影响**：用户名写入审计 `ActorName`（`varchar(128)`）触发数据库错误，匿名可造成 500；超大密码进入 Argon2，造成 CPU/内存放大；超长邮箱在注册、建号、邮箱变更与初始化路径触发 500。
- **证据**：[AuthEndpoints.cs](../src/Mc609.Management/Endpoints/AuthEndpoints.cs#L34)、[LoginService.cs](../src/Mc609.IdP/Services/LoginService.cs#L40)、[PlatformConfiguration.cs](../src/Mc609.Data/Configurations/PlatformConfiguration.cs#L27)、[Validation.cs](../src/Mc609.Management/Infrastructure/Validation.cs#L146)。
- **方向**：登录入口复用 `ValidateUserName` 并限制密码 1–128；邮箱统一限制 ≤256；审计写入做防御性截断。

#### B09 限流顺序与键位不合理

- **触发**：携带无效 Cookie 持续请求受保护的 `/api/account/*`。
- **影响**：`UseAuthentication` 在 `UseRateLimiter` 之前，未认证请求在限流前就返回 401，但会话查询已执行；账户/管理 API 没有限流策略。
- **证据**：[Program.cs](../src/Mc609.Host/Program.cs#L85)、[RateLimiting.cs](../src/Mc609.Host/Infrastructure/RateLimiting.cs#L22)。
- **方向**：把限流移到鉴权之前（路由已选中即可）；给账户 API 增加按用户/IP 的限流；与 B02 一起使用真实客户端 IP。

#### B10 多账号同时登录的会话层阻塞

- **结论**：`identity.sessions` 支持同一浏览器多个 `sid` 共存，数据模型基本可用；阻塞在 Cookie、轮换、登出与前端状态。
- **证据**：
  - [SessionRotationService.cs](../src/Mc609.IdP/Services/SessionRotationService.cs#L22)：登录成功即撤销 Cookie 指向的旧 `sid`，不比较用户；登录账号 B 会注销账号 A 的会话与令牌。
  - [SessionCookie.cs](../src/Mc609.IdP/Security/SessionCookie.cs#L12)：只保存一个 `sid`。
  - [AuthEndpoints.cs](../src/Mc609.Management/Endpoints/AuthEndpoints.cs#L110)：登出只清当前会话。
  - [EndSessionEndpoint.cs](../src/Mc609.IdP/Endpoints/EndSessionEndpoint.cs#L93)：hint 匹配当前会话时清 Cookie，无法精确移除 jar 中的某个账号。
  - [AuthorizeRequestValidator.cs](../src/Mc609.IdP/Services/AuthorizeRequestValidator.cs#L145)：`prompt=select_account` 直接拒绝（修复前）。
  - [AuthEndpoints.cs](../src/Mc609.Management/Endpoints/AuthEndpoints.cs#L128)：`/me` 只返回当前用户。
  - [AuthorizationRequestCookie.cs](../src/Mc609.IdP/Security/AuthorizationRequestCookie.cs#L14)：单 nonce（B12）。
- **方向**：新增受 Data Protection 保护的账号 jar Cookie（最多 5 个账号，活动 sid 仍由会话 Cookie 表示，不重复保存）；`SessionRotationService` 只在同用户时撤销旧会话；登出/注销按账号移除；实现 `prompt=select_account` 与账号切换 API；前端切换账号时清空查询缓存或按账号分区；切换持有 `platform.admin` 的账号必须重认证；非活动账号按各自空闲过期。P3 决策修订为“撤销同账号旧会话”。
- **状态**：已按[多账号同时登录方案](多账号同时登录方案.md)实现（2026-11-17）。jar 只保存 `userId + sid + 最近使用时间`，活动账号仍由 `mc609.session` 表示；切换管理账号由服务端返回 `reauth_required`；退出后自动激活最近使用的普通账号，管理账号必须重新验证。

#### B11 opaque token 与资源服务器契约存在空白

- **触发**：不经网关直连的业务服务收到 opaque access token。
- **影响**：无法验证令牌，也无法获知 `aud`/scope；userinfo 是身份端点，不提供业务授权信息。设计文档要求资源服务器校验 JWT，与当前 opaque token 事实冲突。
- **证据**：[TokenIssuer.cs](../src/Mc609.IdP/Services/TokenIssuer.cs#L19)；《OIDC安全边界》§2、§6.1；《阶段2-方案》明确不做 introspection。
- **方向**：阶段 4 方案中明确二选一：只允许网关访问业务资源（推荐，沿用 Phantom Token），或增加 RFC 7662 introspection / 改为 JWT access token。在此之前不要让业务服务直接暴露。
- **状态**：已选择网关独占访问并写入阶段 4 方案（2026-11-17）。IdP 侧内部 JWT、身份声明烘焙、资源字段与缓存/撤销抽象已实现并通过本机验收（2026-11-18）；YARP 网关运行时随阶段 4 主体落地。契约只约束 `bearer` 路由；`session` 路由由 SSR 应用自行鉴权，网关不做平台级鉴权。

#### B12 授权请求 nonce Cookie 仍是单值（A10）

- **影响**：两个标签页同时发起不同应用的授权，后一个覆盖前一个的 nonce；多账号场景下会成为常态。
- **证据**：[Mc609Defaults.cs](../src/Mc609.Shared/Mc609Defaults.cs#L39)、[AuthorizeService.cs](../src/Mc609.IdP/Services/AuthorizeService.cs#L324)。
- **方向**：改为“requestId → nonce”的小型映射 Cookie（上限 10 条、过期清理），或按 requestId 命名 Cookie。
- **状态**：已实现（2026-11-17）：`mc609.oidc.requests` 经 Data Protection 保护，最多 10 条，继续/同意/拒绝时按 `requestId` 校验并只移除当前请求；并行授权已验证互不覆盖。

### P2/P3：健壮性、数据与结构问题

| 编号 | 问题 | 证据 | 方向 |
|---|---|---|---|
| B13 | 删除 TOTP/Passkey、变更邮箱不要求密码或 MFA | [AccountEndpoints.cs](../src/Mc609.Management/Endpoints/AccountEndpoints.cs#L157)、[AccountProfileService.cs](../src/Mc609.IdP/Services/AccountProfileService.cs#L53) | 敏感操作要求近期认证或当前密码 |
| B14 | 角色维度 MFA 未实现 | [MfaPolicy.cs](../src/Mc609.IdP/Services/MfaPolicy.cs#L9) | 按阶段 1/2 文档补角色维度，或修订文档 |
| B15 | A20：待邀请账号可直接启用后无法设密码 | [UserAdminService.cs](../src/Mc609.IdP/Services/UserAdminService.cs#L212) | 限制 pending→active，或提供管理员设初始密码 |
| B16 | A23：错误设备码一直显示加载 | [DevicePage.tsx](../web/src/pages/device/DevicePage.tsx#L120) | 先处理错误，再处理加载与数据缺失 |
| B17 | A07 残留：密码登录的 Passkey-only 用户卡在 TOTP 表单 | [LoginMfaService.cs](../src/Mc609.IdP/Services/LoginMfaService.cs#L20)、[LoginPage.tsx](../web/src/pages/auth/LoginPage.tsx#L211) | 增加 Passkey 二阶段或明确引导 |
| B18 | 一次性令牌无清理任务 | [OidcCleanupService.cs](../src/Mc609.IdP/Services/OidcCleanupService.cs#L65) | 增加过期/已用 one_time_tokens 清理 |
| B19 | 撤销/清理路径缺索引 | 迁移 DDL | 补 `authorization_codes(sid)`、`device_codes(sid/user_id)`、`access_tokens(client_id)`、`refresh_tokens(client_id)`、`authorization_requests(client_id)` |
| B20 | 每请求 6 次权限/会话查询 | [SessionAuthenticationHandler.cs](../src/Mc609.Host/Infrastructure/SessionAuthenticationHandler.cs#L58)、[PermissionService.cs](../src/Mc609.IdP/Services/PermissionService.cs#L14) | 按用户缓存权限快照并写后失效 |
| B21 | 无全局异常处理 | [BusinessErrorMiddleware.cs](../src/Mc609.Host/Infrastructure/BusinessErrorMiddleware.cs#L14) | 增加统一异常处理器与 trace id |
| B22 | 账户 API 无 `no-store` | [AccountProfileEndpoints.cs](../src/Mc609.Management/Endpoints/AccountProfileEndpoints.cs#L21) | 认证类 API 统一 no-store |
| B23 | 非回环 http issuer 被允许 | [Validation.cs](../src/Mc609.Management/Infrastructure/Validation.cs#L59) | 仅回环允许 http，其余强制 https |
| B24 | SMTP 密码明文、DP 密钥环明文 | [PlatformSettingsBuilder.cs](../src/Mc609.Platform/PlatformSettingsBuilder.cs#L36)、[Program.cs](../src/Mc609.Host/Program.cs#L34) | 加密存储；生产使用 DPAPI/证书/共享密钥库并备份 |
| B25 | 同意/设备跨 EF+Dapper 无事务；同意唯一冲突未捕获 | [ConsentEndpoints.cs](../src/Mc609.Management/Endpoints/ConsentEndpoints.cs#L147)、[DeviceActivationEndpoints.cs](../src/Mc609.Management/Endpoints/DeviceActivationEndpoints.cs#L131)、[ConsentService.cs](../src/Mc609.IdP/Services/ConsentService.cs#L48) | 同一事务；唯一冲突转幂等成功 |
| B26 | 邀请接受/TOTP 确认/注册并发唯一冲突未映射 | [InvitationService.cs](../src/Mc609.IdP/Services/InvitationService.cs#L121)、[TotpService.cs](../src/Mc609.IdP/Services/TotpService.cs#L68) | 捕获唯一冲突转 409 |
| B27 | 初始化竞态 | [SetupEndpoints.cs](../src/Mc609.Management/Endpoints/SetupEndpoints.cs#L164) | 与 B07 一起加锁或唯一不变量 |
| B28 | 管理员结束会话不校验 sid 属于路径用户 | [UserSessionsEndpoints.cs](../src/Mc609.Management/Endpoints/UserSessionsEndpoints.cs#L52) | 校验 sid 归属或改接口语义 |
| B29 | 会话滑动续期无绝对上限；sid 为 GUIDv7（74 位随机） | [SessionAuthenticationHandler.cs](../src/Mc609.Host/Infrastructure/SessionAuthenticationHandler.cs#L113)、[SessionIssuer.cs](../src/Mc609.IdP/Services/SessionIssuer.cs#L28) | 增加绝对上限；提高 sid 熵 |
| B30 | Passkey `UserVerification=Preferred` 却默认计入 MFA | [PasskeyService.cs](../src/Mc609.IdP/Services/PasskeyService.cs#L62) | 要求 UV 或明确策略语义 |
| B31 | refresh 签发的 ID Token 仍带 nonce | [TokenIssuer.cs](../src/Mc609.IdP/Services/TokenIssuer.cs#L201) | 按 OIDC Core §12.2 去除 |
| B32 | `SetupTestEmailRequest.Smtp` 可为 null | [SetupContracts.cs](../src/Mc609.Management/Contracts/SetupContracts.cs#L25) | 改可空并校验 |
| B33 | `/health` 泄露数据库异常 | [DatabaseHealthCheck.cs](../src/Mc609.Host/Infrastructure/DatabaseHealthCheck.cs#L22) | 返回通用描述 |
| B34 | 同意/设备批准与拒绝没有审计记录 | `ConsentEndpoints`、`DeviceActivationEndpoints` | 记录决策、用户、IP 与结果 |
| B35 | SMTP 在请求/事务内同步发送 | 注册、邮箱变更、邀请 | 后台队列或 outbox，至少设置超时 |
| B36 | 登录失败计数非原子 | [UserService.cs](../src/Mc609.IdP/Services/UserService.cs#L172) | 改为原子 UPDATE 递增 |
| B37 | A17：过期超过 5 分钟的 ID Token hint 导致退出失败 | [SigningKeyService.cs](../src/Mc609.IdP/Services/SigningKeyService.cs#L174) | 接入真实 RP 前处理 |
| B38 | A22：注册路径丢失 OIDC 上下文 | [RegisterPage.tsx](../web/src/pages/auth/RegisterPage.tsx#L124) | 保留并校验 returnUrl |
| B39 | A12：native 回环使用注册端口 | [AuthorizeRequestValidator.cs](../src/Mc609.IdP/Services/AuthorizeRequestValidator.cs#L70) | 首个 native 客户端前改为绑定实际请求 URI |
| B40 | R02：离线同意仍是客户端级 | [ConsentService.cs](../src/Mc609.IdP/Services/ConsentService.cs#L21) | 阶段 4 引入资源级 |
| B41 | 未知 `/api/*` 返回 SPA HTML | [Program.cs](../src/Mc609.Host/Program.cs#L92) | 增加 `/api/{**rest}` 404 |
| B42 | 迁移失败继续启动 | [Program.cs](../src/Mc609.Host/Program.cs#L114) | 生产 fail-fast 或 readiness 失败 |
| B43 | DP 密钥环丢失导致签名私钥/TOTP 不可用；多实例需共享 | 见 B24 | 部署阶段处理 |
| B44 | `ClientStore` 每次 token/authorize 五表 join | [ClientStore.cs](../src/Mc609.IdP/Stores/ClientStore.cs#L16) | 阶段 4 前加缓存与失效 |
| S01 | 服务类超过 300 行 | `RoleService` 708、`ClientAdminService` 619、`AuthorizeService` 580、`TokenIssuer` 480、`UserAdminService` 388、`AuthorizeRequestValidator` 359、`PasskeyService` 342、`DeviceCodeStore` 329 | 按主题拆分 |
| S02 | 前端页面超过 250 行 | `SetupPage` 388、`UserDetailPage` 359、`LoginPage` 345、`ClientsPage` 293；`Skeleton` 369 | 拆子组件/变体文件 |
| S03 | 端点内写业务与直接访问数据库 | `ConsentEndpoints`、`DeviceActivationEndpoints`、`SetupEndpoints`、`AccountEndpoints`、`UserSessionsEndpoints` | 下沉到 IdP 服务 |
| S04 | 编译告警 | `LoginMfaService` 未用 `clock`；`PasskeyService` 未用 `ex` ×2；`SmtpEmailSender` 可空密码 | 已处理（2026-11-17）：清理未用参数与异常变量，构建 0 警告 |
| S05 | 文档索引与重复行 | `docs/README.md` 未登记第三轮；《数据访问约定》§9 的 `DeviceCodeStore` 行重复 | 已处理（2026-11-17）：README 已登记第三轮，重复行已删除 |

## 条件风险与待确认语义

### R01 授权码重放撤族与令牌插入存在竞态

第三轮已确认并入 B04，由 B04 的事务边界方案统一处理；以下保留原始分析。

授权码兑换先独立提交 `used_at`，随后签发令牌；并行重放可能在首次请求插入令牌之前完成按族撤销。撤销操作只更新已有令牌行，没有持久化的族撤销状态，随后插入的令牌可能仍有效。该交错可由代码推导，但未动态复现。

证据：[AuthorizationCodeGrantHandler.cs](../src/Mc609.IdP/Services/Grants/AuthorizationCodeGrantHandler.cs#L81)、[AuthorizationCodeStore.cs](../src/Mc609.IdP/Stores/AuthorizationCodeStore.cs#L84)、[TokenRevocationStore.cs](../src/Mc609.IdP/Stores/TokenRevocationStore.cs#L60)。建议研究族撤销状态与同一事务或共同锁下的签发条件，不能仅调整两个更新的先后顺序。

### R02 离线同意的资源粒度需要产品确认

当前离线同意按用户和客户端查询，写入时 resource 为空；拒绝离线访问会撤销该用户和客户端下所有 refresh token。安全边界中部分措辞是“该客户端/资源”，因此需确认是客户端级同意还是资源级同意。若要求资源级，当前行为可能跨资源复用同意或连带撤销；在语义明确之前不作为确定缺陷。

证据：[ConsentService.cs](../src/Mc609.IdP/Services/ConsentService.cs#L21)、[ConsentEndpoints.cs](../src/Mc609.Management/Endpoints/ConsentEndpoints.cs#L165)、[OIDC安全边界](OIDC安全边界.md)。

## 建议处理顺序与验收

第一轮为 A01、A02、A05、A08、A13、A19，并附带 A06 的 UserInfo 子项与 A24；第二轮为 A04、A07、A09、A11、A14、A15、A18、A21。第一轮与第二轮均已实现并通过代码复核，运行验收后置。

第三轮（2026-11-17）已确认全部 P0/P1 纳入阶段 4 前必修，建议按以下顺序：

1. **安全边界**：B01（账户 API audience）→ B02（转发头信任）→ B09（限流顺序）→ B03（安全响应头）→ B07/B27（初始化端点与竞态）。已完成，2026-11-17。
2. **令牌正确性**：B04（签发事务边界，含 R01）→ B05（刷新宽限）→ B06（缩权生效）。已完成，2026-11-17。
3. **输入与边界**：B08（登录/邮箱长度）→ B11（资源服务器契约写入阶段 4 方案）。文档收口于 2026-11-17；IdP 侧实现于 2026-11-18 通过本机验收。
4. **多账号**：已完成 B10 与 B12（含 P3 修订与 `prompt=select_account`），2026-11-17。
5. **健壮性与结构**：B13–B44 按影响排序；S01–S05 随相关文件改动分批处理。

多账号已确认决策见《多账号同时登录：已确认决策》。A12、A17、R02 仍按原门槛留档；A03、A06、A10、A16、A20、A22、A23、R01 已并入第三轮，不再作为独立留档项。B10 与 P3 修订的实施方案见[多账号同时登录方案](多账号同时登录方案.md)，已于 2026-11-17 确认并实现。

项目不编写自动化测试。修复阶段应在本机可运行的模拟环境中，提供操作步骤供项目负责人验收；每个问题至少覆盖上述触发条件及相应正常流程。并发问题需要专门的可观察验收步骤，不能把本次静态审计当作运行验证。

不将阶段 2 已接受的单实例、Bearer 令牌及未实现的后续阶段能力列为缺陷；不将 `users.write` / `groups.write` 可分配角色单独定性为越权，因为现有阶段 2 文档明确将相关接口交由这些权限控制。第三轮新增的 P2/P3 是审计判断，不自动扩大阶段 4 范围；其中 P0/P1 已经项目负责人确认纳入阶段 4 前必修。
