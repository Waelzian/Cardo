using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Infrastructure;

/// <summary>网关绑定保存期规则：用途、SNI、TLS 协议与客户端 CA；证书材料由平台中心校验。</summary>
public static class CertificateBindingRules
{
    private static readonly string[] Protocols = ["TLSv1.1", "TLSv1.2", "TLSv1.3"];

    public static CertificateBindingValues Validate(CertificateBindingUpsertRequest request)
    {
        var usage = request.Usage?.Trim().ToLowerInvariant() ?? string.Empty;

        if (!CertificateUsages.IsValid(usage))
        {
            throw BusinessErrorException.Invalid("invalid_certificate_usage", "证书用途只能是 server 或 client。");
        }

        var snis = (request.Snis ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (snis.Any(x => !GatewayValidation.IsCertificateHostname(x)))
        {
            throw BusinessErrorException.Invalid("invalid_sni", "证书 SNI 必须是合法主机名（可带 *. 通配）。");
        }

        if (usage == CertificateUsages.Server && snis.Count == 0)
        {
            throw BusinessErrorException.Invalid("certificate_without_sni", "server 证书至少需要一个 SNI。");
        }

        if (usage == CertificateUsages.Client && snis.Count > 0)
        {
            throw BusinessErrorException.Invalid("client_certificate_sni", "client 证书不绑定 SNI。");
        }

        var protocols = (request.SslProtocols ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (protocols.Any(x => !Protocols.Contains(x, StringComparer.Ordinal)))
        {
            throw BusinessErrorException.Invalid("invalid_ssl_protocol", "SSL 协议只能是 TLSv1.1、TLSv1.2 或 TLSv1.3。");
        }

        var clientCa = string.IsNullOrWhiteSpace(request.ClientCa) ? null : request.ClientCa.Trim();
        var clientDepth = request.ClientDepth ?? 1;

        if (clientDepth is < 0 or > 16)
        {
            throw BusinessErrorException.Invalid("invalid_client_depth", "客户端证书链深度需在 0 到 16 之间。");
        }

        if (clientCa is not null && !clientCa.Contains("BEGIN CERTIFICATE", StringComparison.Ordinal))
        {
            throw BusinessErrorException.Invalid("invalid_client_ca", "客户端 CA 必须是 PEM 证书。");
        }

        return new CertificateBindingValues(
            usage,
            snis,
            protocols,
            clientCa,
            clientDepth);
    }
}

public sealed record CertificateBindingValues(
    string Usage,
    List<string> Snis,
    List<string> SslProtocols,
    string? ClientCa,
    int ClientDepth);
