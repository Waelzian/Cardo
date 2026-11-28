using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Cardo.GatewayControl.Security;

/// <summary>面板代理监听端口的 TLS 证书；由 Host 启动时加载/生成并注册为单例。</summary>
public sealed class AgentEndpointCertificate
{
    public AgentEndpointCertificate(X509Certificate2 certificate)
    {
        Certificate = certificate;
        Sha256 = Convert.ToHexString(SHA256.HashData(certificate.RawData)).ToLowerInvariant();
        Pem = certificate.ExportCertificatePem();
    }

    public X509Certificate2 Certificate { get; }

    public string Sha256 { get; }

    public string Pem { get; }
}
