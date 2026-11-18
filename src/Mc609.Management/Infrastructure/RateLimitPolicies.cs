namespace Mc609.Management.Infrastructure;

public static class RateLimitPolicies
{
    /// <summary>登录：按 IP 限制，防止在线暴力破解。</summary>
    public const string Login = "mc609-login";

    /// <summary>注册、邀请接受、验证邮件重发等公开写操作。</summary>
    public const string PublicWrite = "mc609-public-write";

    /// <summary>邀请接受单独计数，避免与注册互相挤占。</summary>
    public const string InvitationAccept = "mc609-invitation-accept";

    /// <summary>MFA 校验：验证码尝试次数必须单独限流。</summary>
    public const string MfaVerify = "mc609-mfa-verify";

    /// <summary>敏感操作再认证：按会话 + IP 限流，避免持会话者恶意锁定账号。</summary>
    public const string StepUp = "mc609-step-up";
}
