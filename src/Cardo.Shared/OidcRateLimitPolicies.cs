namespace Cardo.Shared;

/// <summary>OIDC 端点限流策略名。IdP 与 Host 共用，避免 IdP 引用 Management。</summary>
public static class OidcRateLimitPolicies
{
    public const string Authorize = "cardo-oidc-authorize";
    public const string Token = "cardo-oidc-token";
    public const string UserInfo = "cardo-oidc-userinfo";
    public const string Consent = "cardo-oidc-consent";
    public const string DeviceAuthorization = "cardo-oidc-device-authorization";
    public const string DeviceActivation = "cardo-oidc-device-activation";
    public const string Revocation = "cardo-oidc-revocation";
}
