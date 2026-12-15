using Cardo.Shared.Endpoints;

namespace Cardo.Host.PanelAuth;

/// <summary>控制面板 BFF 与 IdP 连接配置。对外地址只有一个事实源：Panel:PublicBaseUrl。</summary>
public sealed class PanelOptions
{
    public const string SectionName = "Panel";

    /// <summary>面板对外纯 origin，例如 https://panel.example.com。</summary>
    public string PublicBaseUrl { get; set; } = string.Empty;

    public int SessionIdleHours { get; set; } = 8;

    public int SessionAbsoluteHours { get; set; } = 168;

    public int BreakGlassMinutes { get; set; } = 30;

    /// <summary>可选：首次启动时写入的本地 break-glass 口令；初始化向导会生成并覆盖。</summary>
    public string? BreakGlassInitialPassword { get; set; }

    public PanelOidcOptions Oidc { get; set; } = new();

    public string NormalizedPublicBaseUrl(bool requireHttps = false)
        => CardoUrl.RequireOrigin(PublicBaseUrl, "Panel:PublicBaseUrl", requireHttps);

    /// <summary>OIDC 回调固定由公开基址派生，不再单独配置。</summary>
    public string RedirectUri(bool requireHttps = false)
        => CardoUrl.Combine(NormalizedPublicBaseUrl(requireHttps), "/auth/callback");

    public string PostLogoutRedirectUri(bool requireHttps = false)
        => CardoUrl.Combine(NormalizedPublicBaseUrl(requireHttps), "/login");
}

public sealed class PanelOidcOptions
{
    public string ClientId { get; set; } = "cardo-control-plane";

    public string ClientSecret { get; set; } = string.Empty;

    public string Scope { get; set; } = "openid profile email cardo.panel offline_access";
}

/// <summary>控制面访问 IdP 的地址与服务令牌。</summary>
public sealed class IdpConnectionOptions
{
    public const string SectionName = "Idp";

    /// <summary>IdP 对外 origin；OIDC issuer 的唯一来源。</summary>
    public string Issuer { get; set; } = string.Empty;

    /// <summary>控制面调用 IdP 内部 API 的基址；为空时回退到 Issuer（同机/同一入口部署）。</summary>
    public string InternalUrl { get; set; } = string.Empty;

    public string InternalApiToken { get; set; } = string.Empty;

    public string NormalizedIssuer(bool requireHttps = false)
        => CardoUrl.RequireOrigin(Issuer, "Idp:Issuer", requireHttps);

    /// <summary>内部 API 基址；不做 https 强制，内网可以是 http。</summary>
    public string NormalizedInternalUrl()
        => string.IsNullOrWhiteSpace(InternalUrl)
            ? NormalizedIssuer()
            : CardoUrl.RequireOrigin(InternalUrl, "Idp:InternalUrl");
}
