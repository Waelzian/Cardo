namespace Cardo.Identity;

/// <summary>IdP 部署配置。issuer 是对外 origin，必须与浏览器访问地址一致。</summary>
public sealed class IdpOptions
{
    public const string SectionName = "Idp";

    public string Issuer { get; set; } = string.Empty;

    public string InternalApiToken { get; set; } = string.Empty;

    public IdpPanelClientOptions Panel { get; set; } = new();

    /// <summary>规范化 issuer：只允许绝对 http/https origin。</summary>
    public string NormalizedIssuer()
    {
        if (string.IsNullOrWhiteSpace(Issuer)
            || !Uri.TryCreate(Issuer.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException(
                "Idp:Issuer 未配置或不是合法的 http/https origin；IdP 拒绝启动。");
        }

        return uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
    }
}

public sealed class IdpPanelClientOptions
{
    public string ClientId { get; set; } = "cardo-control-plane";

    public string ClientSecret { get; set; } = string.Empty;

    public string RedirectUri { get; set; } = string.Empty;

    public string PostLogoutRedirectUri { get; set; } = string.Empty;
}
