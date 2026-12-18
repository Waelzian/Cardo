namespace Cardo.Data.Entities;

public static class CertificateUsages
{
    public const string Server = "server";
    public const string Client = "client";

    public static bool IsValid(string value) => value is Server or Client;
}

public static class CertificateBindingStatuses
{
    /// <summary>手工证书已绑定，等待网关发布。</summary>
    public const string Pending = "pending";

    /// <summary>ACME 证书系统发布进行中。</summary>
    public const string Syncing = "syncing";

    /// <summary>当前材料版本已进入数据面。</summary>
    public const string Applied = "applied";

    /// <summary>系统发布失败，等待重试或人工发布。</summary>
    public const string Failed = "failed";

    /// <summary>目标网关未开启证书推送，ACME 材料暂不自动下发。</summary>
    public const string Blocked = "blocked";

    public static bool IsValid(string value)
        => value is Pending or Syncing or Applied or Failed or Blocked;

    public static bool IsInFlight(string value) => value == Syncing;
}

/// <summary>
/// 网关 TLS 绑定：把平台证书挂到某个网关实例，并承载 APISIX ssl 对象特有的
/// SNI、用途、TLS 协议与客户端 CA。APISIX SSL 资源 ID 使用绑定 ID。
/// </summary>
public sealed class GatewayCertificateBinding
{
    public Guid Id { get; set; }

    public Guid EnvironmentId { get; set; } = Cardo.Shared.WorkspaceDefaults.DefaultEnvironmentId;

    public Guid DeploymentId { get; set; }

    public Guid CertificateId { get; set; }

    /// <summary>同一部署内唯一，用于界面展示与发布说明。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>取值见 <see cref="CertificateUsages"/>。</summary>
    public string Usage { get; set; } = CertificateUsages.Server;

    /// <summary>server 证书至少一个 SNI；client 证书为空。</summary>
    public List<string> Snis { get; set; } = [];

    public List<string> SslProtocols { get; set; } = [];

    /// <summary>server 证书开启双向 TLS 时的客户端 CA（PEM）。</summary>
    public string? ClientCa { get; set; }

    public int ClientDepth { get; set; } = 1;

    /// <summary>期望的证书材料版本。</summary>
    public int MaterialVersion { get; set; } = 1;

    /// <summary>已进入数据面的材料版本；0 表示尚未应用。</summary>
    public int AppliedMaterialVersion { get; set; }

    /// <summary>取值见 <see cref="CertificateBindingStatuses"/>。</summary>
    public string Status { get; set; } = CertificateBindingStatuses.Pending;

    /// <summary>最近一次证书系统发布；终态后清空。</summary>
    public Guid? SyncReleaseId { get; set; }

    /// <summary>不含私钥与 DNS 凭据的错误摘要。</summary>
    public string? LastError { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public GatewayDeployment? Deployment { get; set; }

    public Certificate? Certificate { get; set; }
}
