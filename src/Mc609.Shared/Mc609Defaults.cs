namespace Mc609.Shared;

public static class Mc609Defaults
{
    /// <summary>会话认证方案，实现见 Host 的 SessionAuthenticationHandler。</summary>
    public const string SessionScheme = "Mc609.Session";

    /// <summary>opaque access token 认证方案，实现见 Host 的 AccountBearerAuthenticationHandler。</summary>
    public const string BearerScheme = "Mc609.Bearer";

    public const string CookieName = "mc609.session";

    /// <summary>浏览器账号 jar：保存最多 5 个账号的 sid，活动账号仍由 <see cref="CookieName"/> 指向。</summary>
    public const string AccountJarCookieName = "mc609.accounts";

    /// <summary>Bearer 令牌所属客户端；会话请求没有该 claim。</summary>
    public const string ClientIdClaim = "mc609:client";

    /// <summary>Bearer 令牌携带的授权范围，每个范围一条。</summary>
    public const string ScopeClaim = "scope";

    /// <summary>账户 API：会话或 Bearer 均可，范围校验在端点上完成。</summary>
    public const string AccountApiPolicy = "Mc609.AccountApi";

    /// <summary>账户 API：只接受浏览器会话，用于密码、邮箱与授权管理。</summary>
    public const string AccountSessionPolicy = "Mc609.AccountSession";

    /// <summary>敏感操作策略。级别由端点元数据 <c>SensitiveOperationMetadata</c> 决定。</summary>
    public const string SensitivePolicy = "Mc609.Sensitive";

    /// <summary>要求所有变更请求携带该请求头，用于阻断跨站表单提交。</summary>
    public const string RequestedWithHeader = "X-Requested-With";
    public const string RequestedWithValue = "mc609-console";

    public const string PermissionClaim = Mc609Permissions.ClaimType;
    public const string RoleClaim = "mc609:role";
    public const string SessionIdClaim = "mc609:sid";
    public const string AuthMethodClaim = "mc609:amr";
    public const string AuthTimeClaim = "mc609:auth_time";

    /// <summary>最近一次 step-up 的时间与因子；未做过 step-up 时不存在。</summary>
    public const string ElevatedAtClaim = "mc609:elevated_at";
    public const string ElevatedMethodClaim = "mc609:elevated_method";

    /// <summary>OIDC 端点使用的 CORS 策略名。</summary>
    public const string OidcCorsPolicy = "Mc609.Oidc";

    /// <summary>账户 API 资料端点使用的 CORS 策略名，只放行已登记 SPA origin。</summary>
    public const string AccountCorsPolicy = "Mc609.AccountApiCors";

    /// <summary>
    /// 交互式授权请求的浏览器 nonce 映射 Cookie，HttpOnly。
    /// 值为 requestId → nonce 的小型映射，支持多标签页并行授权。
    /// </summary>
    public const string OidcRequestCookieName = "mc609.oidc.requests";
}
