using Mc609.Platform;
using Mc609.Shared.Abstractions;

namespace Mc609.IdP.Services;

/// <summary>解析平台 issuer。平台访问地址必须是纯 origin，OIDC 发现与所有 iss 都使用该值。</summary>
public sealed class OidcIssuerAccessor(PlatformSettingsStore settings)
{
    public async Task<string> GetIssuerAsync(CancellationToken cancellationToken)
    {
        var snapshot = await settings.GetAsync(cancellationToken);
        return Normalize(snapshot.PublicBaseUrl);
    }

    public async Task<string> EndpointAsync(string path, CancellationToken cancellationToken)
        => (await GetIssuerAsync(cancellationToken)) + path;

    public static string Normalize(string? publicBaseUrl)
    {
        if (string.IsNullOrWhiteSpace(publicBaseUrl)
            || !Uri.TryCreate(publicBaseUrl.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            throw new BusinessErrorException(
                503,
                "issuer_unavailable",
                "平台访问地址尚未配置，OIDC 端点暂不可用。");
        }

        return uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
    }
}
