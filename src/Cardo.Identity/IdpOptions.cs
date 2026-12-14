using Cardo.Shared.Endpoints;

namespace Cardo.Identity;

/// <summary>IdP 部署配置。issuer 是对外 origin，必须与浏览器访问地址一致。</summary>
public sealed class IdpOptions
{
    public const string SectionName = "Idp";

    /// <summary>IdP 对外纯 origin；OIDC issuer 的唯一来源。</summary>
    public string Issuer { get; set; } = string.Empty;

    public string InternalApiToken { get; set; } = string.Empty;

    /// <summary>规范化 issuer：只允许绝对 http/https origin。</summary>
    public string NormalizedIssuer(bool requireHttps = false)
        => CardoUrl.RequireOrigin(Issuer, "Idp:Issuer", requireHttps);
}
