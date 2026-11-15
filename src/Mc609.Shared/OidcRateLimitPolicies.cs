namespace Mc609.Shared;

/// <summary>OIDC 端点限流策略名。IdP 与 Host 共用，避免 IdP 引用 Management。</summary>
public static class OidcRateLimitPolicies
{
    public const string Authorize = "mc609-oidc-authorize";
    public const string Token = "mc609-oidc-token";
    public const string UserInfo = "mc609-oidc-userinfo";
    public const string Consent = "mc609-oidc-consent";
    public const string DeviceAuthorization = "mc609-oidc-device-authorization";
    public const string DeviceActivation = "mc609-oidc-device-activation";
    public const string Revocation = "mc609-oidc-revocation";
}
