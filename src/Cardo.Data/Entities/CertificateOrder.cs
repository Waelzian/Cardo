namespace Cardo.Data.Entities;

public static class CertificateOrderStatuses
{
    /// <summary>订单已创建，授权尚未全部通过。</summary>
    public const string Pending = "pending";

    /// <summary>授权全部通过，可以提交 CSR。</summary>
    public const string Ready = "ready";

    /// <summary>已提交 CSR，等待 CA 签发。</summary>
    public const string Processing = "processing";

    /// <summary>CA 已签发，等待下载。</summary>
    public const string Valid = "valid";

    public const string Completed = "completed";

    public const string Failed = "failed";

    public static bool IsActive(string status)
        => status is Pending or Ready or Processing or Valid;

    public static bool IsValid(string status)
        => status is Pending or Ready or Processing or Valid or Completed or Failed;
}

public static class CertificateOrderStages
{
    public const string OrderCreated = "order_created";
    public const string DnsCreated = "dns_created";
    public const string DnsReady = "dns_ready";
    public const string ChallengeValid = "challenge_valid";
    public const string ReadyToFinalize = "ready_to_finalize";
    public const string Finalized = "finalized";
    public const string Downloading = "downloading";
    public const string Completed = "completed";
    public const string Failed = "failed";

    public static bool IsValid(string stage)
        => stage is OrderCreated or DnsCreated or DnsReady or ChallengeValid
            or ReadyToFinalize or Finalized or Downloading or Completed or Failed;
}

/// <summary>
/// 一次 ACME 订单的持久化状态。订单 URL、DNS 记录与待用证书私钥在关键步骤后立即落库，
/// 控制面重启后可以按订单 URL 继续；完成后清理 TXT 并清空私钥。
/// </summary>
public sealed class CertificateOrder
{
    public Guid Id { get; set; }

    public Guid CertificateId { get; set; }

    public Guid DeploymentId { get; set; }

    /// <summary>本次订单是续期还是首次签发，用于审计动作。</summary>
    public bool Renewal { get; set; }

    /// <summary>ACME 订单资源 URL；恢复时通过 <c>IAcmeContext.Order(Uri)</c> 重建上下文。</summary>
    public string OrderUrl { get; set; } = string.Empty;

    /// <summary>取值见 <see cref="CertificateOrderStatuses"/>。</summary>
    public string Status { get; set; } = CertificateOrderStatuses.Pending;

    /// <summary>取值见 <see cref="CertificateOrderStages"/>，用于界面展示当前步骤。</summary>
    public string Stage { get; set; } = CertificateOrderStages.OrderCreated;

    public List<string> Domains { get; set; } = [];

    /// <summary>JSON 数组：[{provider, zoneId, zoneName, recordId, name, value}]。</summary>
    public string DnsRecords { get; set; } = "[]";

    /// <summary>finalize 前生成的证书私钥密文；成功或失败后清空。</summary>
    public string? CertificateKeyCiphertext { get; set; }

    /// <summary>不含私钥与 DNS 凭据的错误摘要。</summary>
    public string? LastError { get; set; }

    public DateTimeOffset? LastPolledAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public GatewayCertificate? Certificate { get; set; }
}

/// <summary>
/// 证书提醒去重状态。独立于证书行保存，避免后台提醒更新改变证书的并发版本。
/// </summary>
public sealed class CertificateAlertState
{
    public Guid CertificateId { get; set; }

    /// <summary>最近一次提醒时证书的有效状态。</summary>
    public string AlertedStatus { get; set; } = string.Empty;

    public DateTimeOffset AlertedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public GatewayCertificate? Certificate { get; set; }
}
