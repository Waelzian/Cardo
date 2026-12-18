using System.Text.Json.Nodes;
using Cardo.Certificates.Abstractions;
using Cardo.Certificates.Contracts;
using Cardo.Certificates.Security.Dns;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;

namespace Cardo.Certificates.Services;

/// <summary>测试签发配置的 DNS 凭据或 HTTP-01 网关连通性：只做只读校验，不创建或删除记录。</summary>
public sealed class CertificateIssuerTestService(
    CertificateIssuerService issuers,
    DnsProviderResolver dnsProviders,
    IAcmeHttpChallengeResponder? httpResponder = null)
{
    public async Task<CertificateIssuerTestResponse> TestAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var issuer = await issuers.FindAsync(id, cancellationToken);

        try
        {
            var credentials = issuers.ReadCredentials(issuer);

            if (issuer.Provider == CertificateIssuerProviders.Http01)
            {
                if (httpResponder is null)
                {
                    throw BusinessErrorException.Conflict(
                        "http01_responder_missing",
                        "控制面未装配 APISIX HTTP-01 应答器。");
                }

                await httpResponder.TestAsync(TryParseDeploymentId(credentials), cancellationToken);
                return new CertificateIssuerTestResponse(true, "APISIX HTTP-01 网关连通性校验通过。");
            }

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

    internal static Guid? TryParseDeploymentId(JsonObject credentials)
    {
        var raw = credentials["deploymentId"]?.GetValue<string>()?.Trim();
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private static string Truncate(string value)
        => value.Length <= 500 ? value : value[..500];
}
