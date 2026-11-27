# OIDC 协议安全边界

> 文档状态：已确认，2026-11-14。本文是阶段 2、4、7、8 的共同安全基线；实现与验收以此为准。安全边界的变更必须重新确认。

## 1. 边界声明

IdP 的协议安全边界是：在“TLS 由可信代理终止、数据库与管理员可信、客户端与资源服务器履行各自义务”的前提下，保证**授权请求、令牌签发、令牌使用、撤销、同意**这五条链路上的协议级威胁不被利用；不保证终端被攻破、网络被压制、管理员恶意或资源服务器不校验令牌时的安全。

## 2. 信任模型

| 角色 | 信任级别 | 说明 |
|---|---|---|
| IdP 进程、PostgreSQL、签名密钥 | 可信 | 安全边界的基础 |
| 平台管理员 | 可信但审计 | 可创建客户端、配置预授权、轮换密钥 |
| TLS 终止点（Caddy） | 可信 | 生产必须由它终止 TLS；IdP 不自己实现 TLS |
| 机密客户端 | 半可信 | 持有 client secret；泄露后只能冒充自己 |
| 资源服务器（业务服务，仅经网关访问） | 半可信 | 校验内部 JWT 的签名、`iss`、`aud`、`exp`，并执行业务授权；不直接接受 opaque token |
| 用户 | 半可信 | 合法认证后仍可能尝试越权或误点同意 |
| 浏览器、SPA、native、device | 不可信 | 令牌可能被 XSS、恶意应用或用户读取 |
| 网络、redirect_uri、请求参数 | 不可信 | 必须按协议校验，不能信任客户端声明 |

**依赖假设**：生产 TLS 有效；数据库不被未授权读取；系统时钟同步（偏差 ≤ 60 秒）；阶段 2 单实例部署；客户端库正确校验 `state`、`nonce`、`iss`、`aud`、`alg`；业务服务只暴露给网关，客户端持有的 opaque token 只到达网关。直接暴露业务服务不在本边界内。

## 3. 边界内：IdP 必须承担的协议威胁

| 威胁 | 边界内控制 | 依据 | 残余风险 |
|---|---|---|---|
| 授权码拦截、重放 | PKCE S256 强制；码 60 秒、一次性；绑定 client、redirect_uri、user、`sid`、scope、resource、nonce；重复兑换撤销该码签发的令牌 | RFC 7636、RFC 9700、OIDC Core §3.1 | 客户端自身泄露 verifier |
| 开放重定向、mix-up | redirect_uri 精确匹配；禁止 fragment/userinfo；非回环必须 https；授权响应带 `iss` | RFC 6749 §3.1.2、RFC 9207 | 客户端不校验 `iss` |
| 同意/登录/退出 CSRF | Cookie `SameSite=Lax`；同意与设备 API 强制 `X-Requested-With`；无 hint 的 GET 退出转确认页；`state` 原样回传 | OWASP CSRF、OIDC Core | 登录 CSRF 影响较低，不额外做 Origin 强校验 |
| 令牌泄露 | access token 不放查询串；token/userinfo 响应 `no-store`；`Referrer-Policy: no-referrer`；日志脱敏；客户端只持有 opaque token | RFC 6750、RFC 9700 | 客户端日志或浏览器扩展泄露 |
| ID Token 伪造、算法混淆 | 固定算法白名单；校验签名、`iss`、`aud`、`exp`、`iat`、`nonce`、`azp`；拒绝 `none`；JWKS 只发公钥 | OIDC Core §3.1.3.7、RFC 7517 | 客户端不校验签名 |
| Access Token 重放 | 一令牌一资源；短有效期；会话绑定；撤销即时生效；userinfo 校验令牌状态 | RFC 8707、RFC 6750 | Bearer 令牌被盗后在有效期内可重放 |
| Refresh Token 盗用、重放 | 仅 `offline_access` 签发；强制轮换；重用撤销整个令牌族；绝对 30 天；绑定 client 与用户 | RFC 9700 | 攻击者与合法客户端并发刷新时可能触发族撤销 |
| 客户端冒充、密钥爆破 | `client_secret_basic/post`；常数时间比较；未知客户端与错误密钥统一返回 `invalid_client`；密钥哈希存储、可轮换；token 端点限流 | RFC 6749 §2.3 | 机密客户端环境被攻破 |
| Scope/资源越权 | 服务端校验客户端允许的 resource/scope 上限；scope 必须属于目标资源；同意记录覆盖；响应返回实际授予 scope；一次授权最多一个 resource | RFC 8707、OIDC Core | 资源服务器不校验 `aud` |
| 会话固定、劫持 | 登录后新建 `sid`；交互认证成功后撤销同浏览器中同账号的旧会话，保留其他账号（P3 修订）；Cookie `HttpOnly`、固定 `Secure`、`SameSite=Lax`、`Path=/`、无 Domain（非 localhost 必须 HTTPS）；每次请求服务端校验会话；对外列表/撤销只暴露与 `sid` 解耦的 `handle` | OWASP Session Management | 终端被控、恶意浏览器扩展 |
| 点击劫持、XSS | `X-Frame-Options: DENY` 或 `frame-ancestors 'none'`；`nosniff`；React 默认转义；客户端名称/Scope 描述不作为 HTML 渲染 | OWASP | 完整 CSP 留到阶段 9/11 |
| 暴力破解、枚举 | 登录锁定；登录、token、设备、同意、userinfo 分别限流；错误统一；账号不存在也做哈希校验 | OWASP、RFC 9700 | 分布式慢速撞库 |
| 设备码/用户码滥用 | 8 位安全字符集；10 分钟有效；轮询间隔与 `slow_down`；显式批准；用户码尝试限流；一次性 | RFC 8628 | 用户被诱导输入攻击者的用户码 |
| 同意钓鱼、授权疲劳 | 同意页展示客户端名称、资源、Scope；不允许通配 Scope；预授权只能由管理员配置并审计；设备流即使预授权也保留用户确认 | OIDC Core、产品基线 | 用户习惯性点“允许”；管理员创建恶意客户端 |
| 签名密钥泄露、轮换 | 私钥加密存储；JWKS 只发公钥；`kid` 选择；双钥并存；旧钥保留至少 24 小时；轮换仅管理员可做并审计 | RFC 7517、基线 | 主机或密钥环被读取 |
| CORS 配置错误 | OIDC 端点只允许已注册 SPA 回调地址的精确 origin，不用 `*`、不启用 credentials；账户 API 的 CORS 允许 `X-Requested-With` 与账户方法，但跨源账户 API 只支持 Bearer，Cookie 会话限同源 | RFC 6454、RFC 9700 | 管理员登记了不可信 origin |
| 撤销级联、延迟 | 会话撤销与派生令牌在同一事务内完成（自助/管理员/绝对过期/自助删因子统一走 `SessionRevocationService`）；撤销后新兑换的负缓存 ≤1 秒，已铸造内部 JWT 最迟在自身 `exp`（≤300 秒）失效；opaque token 判定按请求读库 | 基线、《数据访问约定》 | 单实例；多实例广播留到阶段 4/8 |
| DoS、资源耗尽 | 请求体大小限制、超时、限流、过期码/令牌清理任务 | OWASP | 网络层 DDoS 由 Caddy/WAF 承担 |
| 日志、审计泄露 | 令牌、密钥、授权码、PKCE verifier 一律不落日志；审计只记标识与摘要；管理操作与同意决策留痕 | 基线 | 数据库管理员可直接读审计表 |
| 参数污染、注入 | 拒绝重复的安全参数；长度上限；错误描述转义；禁止 CRLF；不把客户端输入拼进 SQL/HTML | RFC 6749、OWASP | 实现层疏漏 |

## 4. 边界外：IdP 明确不承担

| 边界外威胁 | 处理方式 |
|---|---|
| 终端、浏览器、操作系统被控 | 依赖设备安全；IdP 只能缩短令牌寿命、支持撤销 |
| 网络层 DDoS、TLS 实现漏洞 | 由 Caddy / WAF / 证书阶段 4、9、10 处理 |
| IdP 主机、数据库、管理员被攻破 | 属于信任边界内；通过审计、最小权限、加密降低影响，不承诺防内部人 |
| 供应链攻击（NuGet/npm/容器镜像） | 依赖版本固定与依赖审计，不在协议层解决 |
| 钓鱼获取用户密码 | 限流、锁定、MFA 降低风险；不承诺识别所有钓鱼 |
| 恶意但合法注册的客户端 | 管理员审批是信任锚；同意页展示真实信息；不防用户自愿授权 |
| 资源服务器不校验签名/`aud`/`exp` | 资源服务器自身责任；IdP 提供 JWKS 与校验文档 |
| SPA 令牌存储被 XSS 读取 | 建议 BFF 或内存存储；IdP 无法控制浏览器存储 |
| 跨站 iframe 静默续期 | `SameSite=Lax` 下不可用；SPA 使用 refresh token 续期 |
| 多实例撤销一致性 | 阶段 2 单实例；阶段 4/8 再做广播与缓存一致性 |
| 前后通道退出通知 | 阶段 8；阶段 2 只做 RP-Initiated Logout |
| DPoP、mTLS、PAR、JARM、`private_key_jwt` | 阶段 2 不做；如需要，优先在阶段 7 评估 |
| 令牌交换与多级委托 | 阶段 7 |
| 用户撤销预授权、已授权客户端管理 | 阶段 3 用户门户 |
| `check_session_iframe`、动态客户端注册、introspection | 不做；资源服务器按 JWT 离线校验 |
| 物理攻击、侧信道、量子计算 | 不做 |

## 5. 实现必须守住的安全不变量

1. 任何用户 access token 都绑定 `client_id`、`sid`、资源；client credentials 令牌无 `sid`。
2. 授权码一次性、60 秒、绑定 PKCE 与 redirect_uri；重复兑换撤销派生令牌。
3. 所有授权码客户端强制 PKCE S256；缺少、`plain`、verifier 不匹配一律拒绝。
4. redirect_uri 精确匹配；native 仅回环地址允许端口通配；禁止 fragment 与 userinfo。
5. refresh token 只在 `offline_access` 下签发；轮换；重用撤销族；绝对有效期不因轮换延长。
6. ID Token 固定算法；校验 `iss`、`aud`、`exp`、`iat`、`nonce`、`azp`；拒绝 `none`。
7. 令牌与授权码只存哈希；客户端密钥只存哈希；签名私钥只存密文；明文只在创建时显示一次。
8. 退出、停用、删除用户必须级联撤销 session、access、refresh、device code，单事务完成。
9. 同意记录必须对应用户看到的 client、resource、scope；预授权只由管理员配置并审计。
10. CORS 只允许注册的 SPA origin；token/userinfo 响应 `no-store`；不回显令牌到 URL。
11. 未知客户端、错误密钥、无效令牌统一错误，不泄露对象是否存在。
12. 所有令牌、密钥、授权码、PKCE verifier 不出现在日志、审计详情和错误响应中。

## 6. 一令牌一资源

这条规则只约束 **access token**。ID Token、refresh token、authorization code、device code 不是 access token，不受此约束。

### 6.1 不变量

1. access token 的 `aud` 永远只有一个值：业务资源标识，或平台 issuer。
2. 绝不签发 `aud` 数组包含多个业务资源的 access token。
3. 授权请求最多一个 `resource`；多个 `resource` 参数直接拒绝。
4. 请求的 Scope 必须全部属于该资源；跨资源 Scope 混在一个请求里直接拒绝。
5. 不传 `resource` 时，只允许平台 Scope（`openid`、`profile`、`email`、`groups`、`offline_access`），`aud=issuer`。
6. ID Token 的 `aud=client_id`；业务服务必须拒绝 ID Token，只接受网关转换的内部 JWT。
7. 网关按路由绑定的资源校验 opaque token 的 `aud`，再转换为内部 JWT；业务服务只校验内部 JWT 的 `aud` 等于自身资源，不直接接收 opaque token。
8. 多 API 客户端按资源分别发起授权；不引入多 audience token，也不在 token 响应里返回多枚 access token。

### 6.2 userinfo 例外

userinfo 是身份端点，不是业务资源。它接受任何**带 `openid` 的用户 access token**，不依赖 `aud`，只校验：

- 令牌未过期、未撤销；
- 是用户令牌，不是 client credentials 令牌；
- 带 `openid` Scope；
- 关联会话未被显式撤销、用户仍启用；
- 客户端被允许使用 `openid`。

userinfo 只返回该用户自己的身份 claims，不做业务授权。平台账户 API（阶段 3）严格要求 `aud=issuer`，业务资源 token 不能调用账户 API。这是端点级例外，不是多 audience 令牌。

### 6.3 多资源与刷新令牌

- 客户端访问多个业务 API 时，按资源分别发起授权请求；SSO、已有同意和 `prompt=none` 可以静默完成后续授权。
- 每个 refresh token 绑定一个资源；多资源客户端持有多个 refresh token。
- 服务间调用由阶段 7 的令牌交换逐资源换发，不向客户端发多 audience token。

### 6.4 业务资源访问路径

- 客户端持有的 opaque access token 只到达网关。
- `bearer` 路由由网关校验 opaque token、按路由绑定的资源检查 `aud`，并转换为内部 JWT 后转发。
- 业务服务只监听内部网络，只接受内部 JWT，不直接接受 opaque token；不实现 RFC 7662 introspection。
- `session` 路由用于 SSR 应用自己的页面会话；网关只转发、不校验 IdP 令牌，不属于本节资源服务器契约。控制台必须标注“平台级鉴权未启用”。

## 7. max_age、prompt 与 auth_time

### 7.1 prompt

| 输入 | 处理 | 失败 |
|---|---|---|
| `prompt=login` | 强制重新认证，新建会话；完成后若已有同意则跳过同意 | 无法认证 → `login_required` |
| `prompt=consent` | 强制显示同意页，即使已有同意或管理员预授权 | 用户拒绝 → `access_denied`；无法显示 → `consent_required` |
| `prompt=none` | 不显示任何认证或同意 UI；条件满足 → 直接发码 | 无会话/需重认证 → `login_required`；需同意 → `consent_required` |
| `prompt=select_account` | 有活动会话时显示账号选择页；无活动会话时登录表单即账号选择；与 `login` 或超出的 `max_age` 同时出现时不再叠加选择页 | 无法选择 → `login_required`；`none` 与其他值同用 → `invalid_request` |
| `prompt=none` + 任意其他值 | 拒绝 | `invalid_request` |
| 未知值或大小写不符 | 拒绝 | `invalid_request` |
| 空字符串、重复参数 | 拒绝 | `invalid_request` |

多值按“认证 → 同意”顺序执行；`prompt=login consent` 先重新认证再强制同意。

### 7.2 max_age

- 非负整数秒；负数、非整数、重复参数 → `invalid_request`。
- `now - auth_time > max_age` 时强制重新认证；`max_age=0` 等价于 `prompt=login`。
- `max_age` 与 `prompt=login` 同时存在：重新认证一次即可。
- `max_age` 与 `prompt=consent`：超龄则先重新认证，再显示同意页。
- `max_age` 与 `prompt=none` 且超龄：`login_required`。
- `max_age` 只作用于授权请求，不作用于 refresh token 和 device authorization。

### 7.3 auth_time

- ID Token 始终携带 `auth_time`。
- 来源是会话 `CreatedAt`，即完成密码/Passkey/MFA 后建立会话的时间；滑动续期不改变。
- `prompt=login` 或 `max_age` 触发的重新认证会新建会话，`auth_time` 取新会话时间。
- refresh 返回的新 ID Token 沿用原 `auth_time`。
- 设备流取用户批准时所在会话的 `CreatedAt`。

### 7.4 重新认证状态机

`/connect/authorize` 需要交互时写入 `identity.authorization_requests`，包含 `request_id`、全部授权参数、浏览器 nonce、用户、`sid`、创建/过期时间。浏览器同时收到 HttpOnly、`SameSite=Lax` 的 nonce 映射 Cookie（`requestId → nonce`，最多 10 条）。登录/同意/账号选择完成后回到 `/authorize?request_id=...`，服务端校验 nonce、用户和会话时间，避免 `prompt=login` 死循环。请求一次性使用，10 分钟过期。

交互认证成功后撤销同浏览器中**同一账号**的旧会话及其派生令牌，再签发新 `sid`，避免孤立会话与会话固定；浏览器中的其他账号会话保留（P3 修订，见[多账号同时登录方案](多账号同时登录方案.md)）。

会话对外标识使用独立的 `handle`（`identity.sessions.handle`）：`/api/account/sessions` 与管理员会话列表只返回 handle，撤销按 handle 反查 sid；sid 只存在于 HttpOnly Cookie、服务端声明与内部查询。只有 `sessions.read` 的账号即使拿到列表也无法接管会话。会话列表包含“空闲已过期但 refresh 仍有效”的会话，并返回 `active`/`refreshable`，用户可直接撤销。Cookie 固定 `Secure`：本机通过 `http://localhost` 访问（浏览器视为安全上下文），非 localhost 必须 HTTPS。

## 8. offline_access

- `offline_access` 是独立授权项，不是登录前置条件。
- 只有请求了 `offline_access` 且用户同意（或已有有效离线同意）才签发 refresh token。
- 管理员预授权覆盖普通 Scope，但 `offline_access` 仍要求用户明确同意；该同意单独记录。
- 用户拒绝离线访问时，授权仍可完成：签发 access token 和 ID Token，不签发 refresh token，token 响应 `scope` 不含 `offline_access`。OIDC Core §11 允许继续签发 access token，但禁止签发 refresh token。
- 如果请求中只有 `offline_access`，授权请求校验返回 `invalid_scope`。
- `prompt=none` 且缺少离线同意：`consent_required`，不静默降级。
- 已存在离线同意时，`prompt=consent` 中取消离线访问视为撤销该同意，并撤销该客户端/资源下的 refresh token。
- refresh token 寿命与会话自然过期解耦：默认 30 天绝对有效期；刷新时校验 refresh token 自身状态、用户启用、会话未被显式撤销，不要求会话 `expires_at > now()`。退出、停用、结束会话仍按 `sid` 撤销。
- `auth_time`、`amr`、`nonce` 存在 refresh token 族上；`end_session` 带有效 `id_token_hint` 时即使会话行已过期也能按 `sid` 撤销。

## 9. 其他已确认约束

- 客户端密钥存 SHA-256 哈希 + 提示前缀，不存可解密明文；签名私钥用 Data Protection 加密。基线文档同步修改。
- 会话 Cookie 使用 `SameSite=Lax`；跨站 iframe silent renew 不支持，SPA 使用 refresh token 续期。
- 浏览器账号 jar 使用 `SameSite=Lax`、`HttpOnly`、Data Protection 加密，最多 5 个账号；活动账号仍由 `cardo.session` 表示。[多账号同时登录方案](多账号同时登录方案.md)
- 授权请求 nonce 使用 `requestId → nonce` 映射 Cookie，最多 10 条；并行授权互不覆盖。
- `scopes_supported` 只列平台 Scope，不暴露业务资源 Scope 清单。
- `groups` 只放 userinfo，不放大 ID Token。
- `acr_values`、`claims`、`request` / `request_uri` 不支持；分别返回 `invalid_request`、`invalid_request`、`request_not_supported` / `request_uri_not_supported`。
- 安全设置变更会回溯存量会话：绝对寿命收紧后按 `created_at + 新寿命` 重新判定，已过期的会话与派生令牌撤销；MFA 策略收紧或因子被禁用时，无法满足新策略的用户的会话被撤销。当前操作者已通过 MFA，不受影响。可用 `max_age` / `prompt=login` 强制重认证。
- client credentials 拒绝 `openid` 与 `offline_access`；userinfo 拒绝 client credentials 令牌。
- refresh token 的 `resource` 不能改变；scope 只能收窄；复用检测有 10 秒宽限，宽限内返回 `invalid_grant` 但不撤销族。

## 10. 决策记录

| 编号 | 决策 |
|---|---|
| A | 阶段 2 不做 DPoP / mTLS，Bearer 令牌的盗用重放风险由短有效期和撤销控制 |
| B | 不做 PAR / JARM / `request` 对象 |
| C | 不做 `private_key_jwt`，阶段 7 再评估 |
| D | 不做前后通道退出通知，阶段 8 |
| E | userinfo 接受带 `openid` 的用户令牌；账户 API 严格 `aud=issuer` |
| F | native 只允许回环地址与 https claimed scheme |
| G | 无 `id_token_hint` 的 GET 退出转确认页 |
| H | 管理员预授权跳过普通 Scope 的同意页，但 `offline_access` 仍需用户同意 |
| R1 | 一令牌一资源 + userinfo 例外 |
| R2 | refresh token 与会话自然过期解耦 |
| R3 | 客户端密钥存哈希，签名私钥加密 |
| R4 | `offline_access` 即使预授权也要求用户同意 |
| P1 | `prompt=select_account` 显示账号选择页；无活动会话时由登录表单选择账号（2026-11-17 修订） |
| P2 | `prompt=consent` 遇到预授权仍显示同意页 |
| P3 | 重新认证成功后只撤销同浏览器中同账号的旧会话，保留其他账号（2026-11-17 修订） |

## 11. 负面验收清单

1. 未注册或错误的 redirect_uri：不重定向，返回错误页。
2. 缺少 PKCE、`plain`、错误 verifier：`invalid_request` / `invalid_grant`。
3. 授权码二次兑换：拒绝并撤销派生令牌。
4. 伪造或篡改 ID Token：示例客户端拒绝。
5. `alg=none` 或非白名单算法：拒绝。
6. 过期或已撤销 access token 调用 userinfo：401。
7. 无 `openid` 的用户令牌调用 userinfo：403 `insufficient_scope`。
8. 未知 client 与错误 secret：统一 `invalid_client`。
9. refresh token 重用：整个令牌族被撤销。
10. 设备码轮询过快：`slow_down`；拒绝：`access_denied`；过期：`expired_token`。
11. 退出后旧 access/refresh token：立即失效。
12. 非注册 origin 的 CORS 预检：拒绝。
13. 跨站或无自定义头的同意/设备批准请求：拒绝。
14. 设备用户码暴力尝试：触发限流。
15. `prompt` / `max_age` 矩阵全部通过。
16. 拒绝 `offline_access` 时登录仍完成，但无 refresh token。
17. 日志抽查：无令牌、密钥、授权码、PKCE verifier。
18. Cookie 与响应头抽查：`HttpOnly`、`SameSite=Lax`、`Secure`（HTTPS）、`no-store`、`frame-ancestors`。
