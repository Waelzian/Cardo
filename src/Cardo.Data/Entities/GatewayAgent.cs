namespace Cardo.Data.Entities;

public static class GatewayAgentStatuses
{
    public const string Active = "active";
    public const string Revoked = "revoked";

    public static bool IsValid(string value) => value is Active or Revoked;
}

/// <summary>
/// 部署下的网关代理。代理主动连接面板，mTLS 客户端证书绑定本记录；
/// capabilities 保存执行器、容器、APISIX 路径与端口等能力。
/// </summary>
public sealed class GatewayAgent
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    /// <summary>绑定的网关实例；1 个代理只管理 1 个实例。</summary>
    public Guid? InstanceId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>取值见 <see cref="GatewayAgentStatuses"/>。</summary>
    public string Status { get; set; } = GatewayAgentStatuses.Active;

    public string? AgentVersion { get; set; }

    public string? Os { get; set; }

    public string? Arch { get; set; }

    /// <summary>能力握手 JSON；面板只读。</summary>
    public string Capabilities { get; set; } = "{}";

    public string? CertificateSerial { get; set; }

    public DateTimeOffset? CertificateExpiresAt { get; set; }

    /// <summary>续期后的旧序列号；保留 24 小时过渡。</summary>
    public string? PreviousCertificateSerial { get; set; }

    public DateTimeOffset? PreviousCertificateExpiresAt { get; set; }

    public DateTimeOffset? LastSeenAt { get; set; }

    public string? LastError { get; set; }

    public DateTimeOffset EnrolledAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public GatewayDeployment? Deployment { get; set; }

    public GatewayInstance? Instance { get; set; }
}

/// <summary>一次性入网 token；只存 SHA-256，15 分钟有效。</summary>
public sealed class GatewayAgentEnrollmentToken
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? UsedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public GatewayDeployment? Deployment { get; set; }
}

/// <summary>面板签发的代理 CA；私钥用 Data Protection 加密。</summary>
public sealed class GatewayAgentCa
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;

    public string CertificatePem { get; set; } = string.Empty;

    public string PrivateKeyCiphertext { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? RotatedAt { get; set; }
}
