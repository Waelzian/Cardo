namespace Mc609.Shared;

public static class Mc609Defaults
{
    /// <summary>会话认证方案，实现见 Host 的 SessionAuthenticationHandler。</summary>
    public const string SessionScheme = "Mc609.Session";
    public const string CookieName = "mc609.session";

    /// <summary>要求所有变更请求携带该请求头，用于阻断跨站表单提交。</summary>
    public const string RequestedWithHeader = "X-Requested-With";
    public const string RequestedWithValue = "mc609-console";

    public const string PlatformAdminClaim = "mc609:platform_admin";
    public const string SessionIdClaim = "mc609:sid";
    public const string AuthMethodClaim = "mc609:amr";
    public const string PlatformAdminPolicy = "PlatformAdmin";
}
