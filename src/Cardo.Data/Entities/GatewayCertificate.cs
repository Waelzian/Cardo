namespace Cardo.Data.Entities;

public static class CertificateUsages
{
    public const string Server = "server";
    public const string Client = "client";

    public static bool IsValid(string value) => value is Server or Client;
}

public static class CertificateSources
{
    public const string Manual = "manual";
    public const string Acme = "acme";

    public static bool IsValid(string value) => value is Manual or Acme;
}

public static class CertificateStatuses
{
    public const string Pending = "pending";
    public const string Issuing = "issuing";

    /// <summary>材料已签发，等待系统发布进入数据面；不等同于签发中的 issuing。</summary>
    public const string SyncPending = "sync_pending";

    public const string Issued = "issued";
    public const string Failed = "failed";
    public const string Expiring = "expiring";
    public const string Expired = "expired";
    public const string SyncFailed = "sync_failed";

    public static bool IsValid(string value)
        => value is Pending or Issuing or SyncPending or Issued or Failed or Expiring or Expired
            or SyncFailed;
}

/// <summary>
/// 部署级 TLS 证书。server 用于 TLS 终止并按 SNI 绑定域名；client 供上游 mTLS 引用。
/// 私钥密文由 Data Protection 加密，接口只回显指纹；ACME 证书由系统写入并标记 system_managed。
/// </summary>
public sealed class GatewayCertificate
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>取值见 <see cref="CertificateUsages"/>。</summary>
    public string Usage { get; set; } = CertificateUsages.Server;

    /// <summary>取值见 <see cref="CertificateSources"/>。</summary>
    public string Source { get; set; } = CertificateSources.Manual;

    /// <summary>系统写入的 ACME 证书不进入草稿差异，用户只读。</summary>
    public bool SystemManaged { get; set; }

    /// <summary>JSON 数组 [{cert,keyCiphertext,keyFingerprint}]；第一对写 cert/key，其余写 certs/keys。</summary>
    public string Pairs { get; set; } = "[]";

    /// <summary>server 证书至少一个 SNI；client 证书为空。</summary>
    public List<string> Snis { get; set; } = [];

    public List<string> SslProtocols { get; set; } = [];

    /// <summary>server 证书开启双向 TLS 时的客户端 CA（PEM）。</summary>
    public string? ClientCa { get; set; }

    public int ClientDepth { get; set; } = 1;

    /// <summary>ACME 证书引用的平台级签发配置。</summary>
    public Guid? AcmeIssuerId { get; set; }

    public List<string> AcmeDomains { get; set; } = [];

    public bool AutoRenew { get; set; }

    /// <summary>取值见 <see cref="CertificateStatuses"/>。</summary>
    public string Status { get; set; } = CertificateStatuses.Issued;

    public DateTimeOffset? NotBefore { get; set; }

    public DateTimeOffset? ExpiresAt { get; set; }

    public DateTimeOffset? LastIssuedAt { get; set; }

    public DateTimeOffset? LastAttemptAt { get; set; }

    /// <summary>最近一次证书系统发布；发布收敛后置空。</summary>
    public Guid? SyncReleaseId { get; set; }

    /// <summary>不含私钥与 DNS 凭据的错误摘要。</summary>
    public string? LastError { get; set; }

    public int RenewalFailures { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public GatewayDeployment? Deployment { get; set; }

    public CertificateIssuer? AcmeIssuer { get; set; }
}

public static class CertificateIssuerProviders
{
    public const string Cloudflare = "cloudflare";
    public const string Aliyun = "aliyun";

    public static bool IsValid(string value) => value is Cloudflare or Aliyun;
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

