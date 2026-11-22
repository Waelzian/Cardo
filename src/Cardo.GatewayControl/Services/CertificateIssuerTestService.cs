using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Security.Dns;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Services;

/// <summary>测试签发配置的 DNS 凭据：只做只读调用，不创建或删除记录。</summary>
public sealed class CertificateIssuerTestService(
    CertificateIssuerService issuers,
    DnsProviderResolver dnsProviders)
{
    public async Task<CertificateIssuerTestResponse> TestAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var issuer = await issuers.FindAsync(id, cancellationToken);

        try
        {
            var credentials = issuers.ReadCredentials(issuer);
            var provider = dnsProviders.Resolve(issuer.Provider);
            await provider.TestAsync(credentials, cancellationToken);
            return new CertificateIssuerTestResponse(true, "DNS 凭据校验通过。");
        }
        catch (BusinessErrorException ex)
        {
            return new CertificateIssuerTestResponse(false, ex.Message);
        }
        catch (Exception ex)
        {
            return new CertificateIssuerTestResponse(false, Truncate(ex.Message));
        }
    }

    private static string Truncate(string value)
        => value.Length <= 500 ? value : value[..500];
}
