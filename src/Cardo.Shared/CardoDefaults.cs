namespace Cardo.Shared;

public static class CardoDefaults
{
    /// <summary>会话认证方案，实现见 IdP 的 IdpSessionAuthenticationHandler。</summary>
    public const string SessionScheme = "Cardo.Session";

    /// <summary>IdP opaque access token 认证方案，实现见 IdP 的 IdpAccessTokenAuthenticationHandler。</summary>
    public const string IdpAccessTokenScheme = "Cardo.IdpAccessToken";

    /// <summary>控制面板 BFF 会话认证方案，实现见 Host 的 PanelAuthenticationHandler。</summary>
    public const string PanelSessionScheme = "Cardo.PanelSession";

    /// <summary>控制面板 BFF 会话 Cookie；只携带随机 sid。</summary>
    public const string PanelCookieName = "cardo.panel";

    /// <summary>面板 OIDC 登录 state/nonce/PKCE Cookie，作用域 /auth。</summary>
    public const string PanelOidcStateCookieName = "cardo.oidc_state";

    public const string PanelBreakGlassClaim = "cardo:break_glass";

    /// <summary>控制面 opaque access token 认证方案，由 Host 通过 IdP introspection 校验。</summary>
    public const string BearerScheme = "Cardo.Bearer";

    /// <summary>网关代理 mTLS 认证方案，实现见 GatewayControl 的 AgentCertificateAuthenticationHandler。</summary>
    public const string AgentScheme = "Cardo.Agent";

    /// <summary>代理协议端点策略：必须持有有效代理客户端证书。</summary>
    public const string AgentPolicy = "Cardo.AgentPolicy";

    /// <summary>证书签发配置只读策略：platform.settings.read 或 certificates.read 任一即可（不含凭据）。</summary>
    public const string CertificateIssuersReadPolicy = "cardo:policy:certificate-issuers-read";

    /// <summary>服务器代理 mTLS 认证方案，实现见 ServerControl 的 ServerAgentAuthenticationHandler。</summary>
    public const string ServerAgentScheme = "Cardo.ServerAgent";

    /// <summary>服务器代理协议端点策略：必须持有有效服务器代理客户端证书。</summary>
    public const string ServerAgentPolicy = "cardo:server-agent";

    /// <summary>统一 gRPC 代理入口策略：网关代理或服务器代理任一有效 mTLS 证书。</summary>
    public const string ControlAgentPolicy = "cardo:control-agent";

    public const string ServerAgentIdClaim = "cardo:server_id";

    public const string AgentIdClaim = "cardo:agent_id";
    public const string AgentDeploymentClaim = "cardo:agent_deployment";

    public const string CookieName = "cardo.session";

    /// <summary>浏览器账号 jar：保存最多 5 个账号的 sid，活动账号仍由 <see cref="CookieName"/> 指向。</summary>
    public const string AccountJarCookieName = "cardo.accounts";

    /// <summary>Bearer 令牌所属客户端；会话请求没有该 claim。</summary>
    public const string ClientIdClaim = "cardo:client";

    /// <summary>Bearer 令牌携带的授权范围，每个范围一条。</summary>
    public const string ScopeClaim = "scope";

    /// <summary>账户 API：会话或 Bearer 均可，范围校验在端点上完成。</summary>
    public const string AccountApiPolicy = "Cardo.AccountApi";

    /// <summary>账户 API：只接受浏览器会话，用于密码、邮箱与授权管理。</summary>
    public const string AccountSessionPolicy = "Cardo.AccountSession";

    /// <summary>账户凭据 API：浏览器会话或首方面板令牌（BFF 转发 Step-up/TOTP 绑定）。</summary>
    public const string AccountPanelPolicy = "Cardo.AccountPanel";

    /// <summary>带 <c>cardo.panel</c> scope 的首方面板 access token 标记。</summary>
    public const string PanelTokenClaim = "cardo:panel_token";

    /// <summary>敏感操作策略。级别由端点元数据 <c>SensitiveOperationMetadata</c> 决定。</summary>
    public const string SensitivePolicy = "Cardo.Sensitive";

    /// <summary>要求所有变更请求携带该请求头，用于阻断跨站表单提交。</summary>
    public const string RequestedWithHeader = "X-Requested-With";
    public const string RequestedWithValue = "cardo-console";

    public const string PermissionClaim = CardoPermissions.ClaimType;
    public const string RoleClaim = "cardo:role";
    public const string SessionIdClaim = "cardo:sid";

    /// <summary>会话对外 handle，仅用于审计与响应标识；不能用它替代 sid 访问服务端会话。</summary>
    public const string SessionHandleClaim = "cardo:sess_handle";
    public const string AuthMethodClaim = "cardo:amr";
    public const string AuthTimeClaim = "cardo:auth_time";

    /// <summary>最近一次 step-up 的时间与因子；未做过 step-up 时不存在。</summary>
    public const string ElevatedAtClaim = "cardo:elevated_at";
    public const string ElevatedMethodClaim = "cardo:elevated_method";

    /// <summary>敏感操作窗口（秒）与是否已有可用 MFA 因子，由 IdP introspection 提供。</summary>
    public const string StepUpWindowClaim = "cardo:step_up_window";
    public const string MfaAvailableClaim = "cardo:mfa_available";

    /// <summary>IdP 计算的有效 MFA 强度方法集合（已按当前 PasskeySatisfiesMfa 等设置过滤）。</summary>
    public const string MfaStrengthClaim = "cardo:mfa_strength";

    /// <summary>OIDC 端点使用的 CORS 策略名。</summary>
    public const string OidcCorsPolicy = "Cardo.Oidc";

    /// <summary>账户 API 资料端点使用的 CORS 策略名，只放行已登记 SPA origin。</summary>
    public const string AccountCorsPolicy = "Cardo.AccountApiCors";

    /// <summary>
    /// 交互式授权请求的浏览器 nonce 映射 Cookie，HttpOnly。
    /// 值为 requestId → nonce 的小型映射，支持多标签页并行授权。
    /// </summary>
    public const string OidcRequestCookieName = "cardo.oidc.requests";
}
