using System.Text.RegularExpressions;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Security;

/// <summary>PEM 规范化：证书材料只保留 CERTIFICATE 块，防止私钥混入证书字段。</summary>
public static partial class PemUtil
{
    [GeneratedRegex(
        @"-----BEGIN CERTIFICATE-----[\s\S]*?-----END CERTIFICATE-----",
        RegexOptions.CultureInvariant)]
    private static partial Regex CertificateBlock();

    public static string CertificateOnly(string pem)
    {
        var matches = CertificateBlock().Matches(pem);

        if (matches.Count == 0)
        {
            throw BusinessErrorException.Invalid("invalid_certificate", "证书必须是 PEM 格式。");
        }

        return string.Join('\n', matches.Select(x => x.Value.Trim()));
    }
}
