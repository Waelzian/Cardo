namespace Cardo.Shared;

/// <summary>账号与会话端点的限流策略名。策略本体由 Host 注册。</summary>
public static class AccountRateLimitPolicies
{
    /// <summary>登录：按 IP 限制，防止在线暴力破解。</summary>
    public const string Login = "cardo-login";

    /// <summary>MFA 校验：验证码尝试次数必须单独限流。</summary>
    public const string MfaVerify = "cardo-mfa-verify";

    /// <summary>敏感操作再认证：按会话 + IP 限流。</summary>
    public const string StepUp = "cardo-step-up";

    /// <summary>匿名写入口：注册、邀请接受、邮箱验证与初始化测试。</summary>
    public const string PublicWrite = "cardo-public-write";

    /// <summary>账号 jar 的列表/切换/移除：按 IP 限制，避免匿名枚举。</summary>
    public const string Accounts = "cardo-accounts";

    /// <summary>初始化邮件测试：匿名且涉及外部连接，单独收紧。</summary>
    public const string SetupTestEmail = "cardo-setup-test-email";
}
