namespace Cardo.Data.Entities;

public static class CertificateSources
{
    public const string Manual = "manual";
    public const string Acme = "acme";

    public static bool IsValid(string value) => value is Manual or Acme;
}

public static class CertificateStatuses
{
    /// <summary>ACME 证书已创建，尚未开始签发。</summary>
    public const string Pending = "pending";

    /// <summary>ACME 证书正在签发或续期。</summary>
    public const string Issuing = "issuing";

    /// <summary>材料已签发；是否已推送到目标由绑定状态表达。</summary>
    public const string Issued = "issued";

    public const string Failed = "failed";
    public const string Expiring = "expiring";
    public const string Expired = "expired";

    public static bool IsValid(string value)
        => value is Pending or Issuing or Issued or Failed or Expiring or Expired;

    public static bool IsIssuanceInProgress(string status)
        => status is Pending or Issuing;
}

/// <summary>
/// 平台级 TLS 证书。证书材料与 ACME 生命周期归证书中心；具体网关的
/// SNI、用途、TLS 协议与客户端 CA 由 <see cref="GatewayCertificateBinding"/> 表达。
/// 私钥以 Data Protection 密文保存，接口只回显指纹。
/// </summary>
public sealed class Certificate
{
    public Guid Id { get; set; }

    public Guid EnvironmentId { get; set; } = Cardo.Shared.WorkspaceDefaults.DefaultEnvironmentId;

    /// <summary>环境内唯一名称；同一证书可绑定多个网关。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>取值见 <see cref="CertificateSources"/>。</summary>
    public string Source { get; set; } = CertificateSources.Manual;

    /// <summary>取值见 <see cref="CertificateStatuses"/>；不含绑定推送状态。</summary>
    public string Status { get; set; } = CertificateStatuses.Issued;

    /// <summary>JSON 数组 [{cert,keyCiphertext,keyFingerprint}]；第一对写 cert/key，其余写 certs/keys。</summary>
    public string Pairs { get; set; } = "[]";

    /// <summary>材料版本；每次手工替换或 ACME 签发成功后递增，用于绑定判断是否待推送。</summary>
    public int MaterialVersion { get; set; } = 1;

    public Guid? AcmeIssuerId { get; set; }

    public List<string> AcmeDomains { get; set; } = [];

    public bool AutoRenew { get; set; }

    public DateTimeOffset? NotBefore { get; set; }

    public DateTimeOffset? ExpiresAt { get; set; }

    public DateTimeOffset? LastIssuedAt { get; set; }

    public DateTimeOffset? LastAttemptAt { get; set; }

    /// <summary>不含私钥与 DNS 凭据的错误摘要。</summary>
    public string? LastError { get; set; }

    public int RenewalFailures { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public CertificateIssuer? AcmeIssuer { get; set; }
}

public static class CertificateIssuerProviders
{
    public const string Cloudflare = "cloudflare";
    public const string Aliyun = "aliyun";
    public const string Dnspod = "dnspod";
    public const string Route53 = "route53";
    public const string Webhook = "webhook";
    public const string Http01 = "http01";

    public static bool IsValid(string value)
        => value is Cloudflare or Aliyun or Dnspod or Route53 or Webhook or Http01;
}

public static class AcmeDirectories
{
    public const string LetsEncryptStaging = "letsencrypt-staging";
    public const string LetsEncryptProduction = "letsencrypt-production";

    public static bool IsValid(string value)
        => value is LetsEncryptStaging or LetsEncryptProduction
           || (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
               || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// 平台级 ACME 签发配置：目录、账户邮箱、续期提前天数、DNS 提供商凭据密文与账户私钥密文。
/// 不随部署克隆，读写需要 platform.settings.write + MFA。
/// </summary>
public sealed class CertificateIssuer
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>取值见 <see cref="CertificateIssuerProviders"/>。</summary>
    public string Provider { get; set; } = CertificateIssuerProviders.Cloudflare;

    /// <summary>取值见 <see cref="AcmeDirectories"/>。</summary>
    public string AcmeDirectory { get; set; } = AcmeDirectories.LetsEncryptStaging;

    public string AccountEmail { get; set; } = string.Empty;

    public int RenewalLeadDays { get; set; } = 30;

    /// <summary>DNS 提供商凭据 JSON 的 Data Protection 密文。</summary>
    public string ProviderCredentialsCiphertext { get; set; } = string.Empty;

    /// <summary>ACME 账户私钥 PEM 的 Data Protection 密文；首次注册后写入。</summary>
    public string? AccountKeyCiphertext { get; set; }

    public bool Enabled { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }
}
