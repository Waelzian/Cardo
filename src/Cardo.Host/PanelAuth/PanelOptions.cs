namespace Cardo.Host.PanelAuth;

/// <summary>控制面板 BFF 与 IdP 连接配置。issuer 必须与 IdP 对外 origin 一致。</summary>
public sealed class PanelOptions
{
    public const string SectionName = "Panel";

    public string PublicBaseUrl { get; set; } = "http://localhost:5080";

    public int SessionIdleHours { get; set; } = 8;

    public int SessionAbsoluteHours { get; set; } = 168;

    public int BreakGlassMinutes { get; set; } = 30;

    /// <summary>首次启动时写入的本地 break-glass 口令；为空则不创建。</summary>
    public string? BreakGlassInitialPassword { get; set; }

    public PanelOidcOptions Oidc { get; set; } = new();

    public string NormalizedPublicBaseUrl()
    {
        if (string.IsNullOrWhiteSpace(PublicBaseUrl)
            || !Uri.TryCreate(PublicBaseUrl.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException(
                "Panel:PublicBaseUrl 未配置或不是合法的 http/https origin；面板拒绝启动。");
        }

        return uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
    }
}

public sealed class PanelOidcOptions
{
    public string ClientId { get; set; } = "cardo-control-plane";

    public string ClientSecret { get; set; } = string.Empty;

    public string RedirectUri { get; set; } = "http://localhost:5080/auth/callback";

    public string PostLogoutRedirectUri { get; set; } = "http://localhost:5080/login";

    public string Scope { get; set; } = "openid profile email cardo.panel offline_access";
}

/// <summary>控制面访问 IdP 的地址与服务令牌。</summary>
public sealed class IdpConnectionOptions
{
    public const string SectionName = "Idp";

    public string Issuer { get; set; } = "http://localhost:5081";

    public string InternalApiToken { get; set; } = string.Empty;

    public string NormalizedIssuer()
    {
        if (string.IsNullOrWhiteSpace(Issuer)
            || !Uri.TryCreate(Issuer.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException(
                "Idp:Issuer 未配置或不是合法的 http/https origin；控制面拒绝启动。");
        }

        return uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
    }
}
