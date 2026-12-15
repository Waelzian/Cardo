using Cardo.Certificates.Models;
using Cardo.Data.Entities;

internal sealed record CertificateSeed(
    string Name,
    string CommonName,
    string Usage,
    List<string> Snis,
    int ValidDays);

internal static class CertificateSeeds
{
    public static CertificateSeed[] For(string stage)
    {
        var serverSni = stage == "staging" ? "staging.cardo.local" : "dev.cardo.local";
        var apiSni = stage == "staging" ? "api.staging.cardo.local" : "api.cardo.local";
        var expiringSni = stage == "staging" ? "expiring.staging.cardo.local" : "expiring.cardo.local";

        return
        [
            new("域名证书", serverSni, CertificateUsages.Server, [serverSni, apiSni], 90),
            new("即将过期证书", expiringSni, CertificateUsages.Server, [expiringSni], 10),
            new("上游客户端证书", "cardo-upstream-client", CertificateUsages.Client, [], 180),
        ];
    }
}
