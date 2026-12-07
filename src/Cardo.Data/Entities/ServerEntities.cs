namespace Cardo.Data.Entities;

public static class ServerStatuses
{
    public const string Active = "active";
    public const string Disabled = "disabled";

    public static bool IsValid(string value) => value is Active or Disabled;
}

/// <summary>
/// 受管服务器。管理面低频写，归 EF Core；运行态（agent 心跳、指标采样）由 Dapper 独占。
/// </summary>
public sealed class ServerNode
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Hostname { get; set; }

    /// <summary>面板展示用的连接地址，可为空。</summary>
    public string? DisplayAddress { get; set; }

    /// <summary>内网地址；网关与应用同内网时优先使用。</summary>
    public string? PrivateIp { get; set; }

    /// <summary>隧道地址（例如 WireGuard/Tailscale）；跨机架互通时使用。</summary>
    public string? TunnelIp { get; set; }

    /// <summary>公网地址；跨地域或外部访问时使用。</summary>
    public string? PublicIp { get; set; }

    /// <summary>标签 JSON 数组。</summary>
    public string Tags { get; set; } = "[]";

    /// <summary>只读服务器禁止执行变更类操作。</summary>
    public bool ReadOnly { get; set; }

    /// <summary>维护状态：阻止新的应用放置/升级，不影响已有容器与停止/卸载。</summary>
    public bool MaintenanceMode { get; set; }

    /// <summary>是否启用文件管理能力；关闭时面板与代理都拒绝文件访问。</summary>
    public bool FilesEnabled { get; set; }

    /// <summary>是否启用终端能力；关闭时面板与代理都拒绝打开终端。</summary>
    public bool TerminalEnabled { get; set; }

    /// <summary>需要审批的动作 JSON 数组，供 M3-B 命令审批使用。</summary>
    public string ApprovalActions { get; set; } = "[]";

    /// <summary>取值见 <see cref="ServerStatuses"/>。</summary>
    public string Status { get; set; } = ServerStatuses.Active;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>服务器代理一次性入网 token；只存 SHA-256，默认 15 分钟有效。</summary>
public sealed class ServerEnrollmentToken
{
    public Guid Id { get; set; }

    public Guid ServerId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? UsedAt { get; set; }

    public Guid? CreatedByUserId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public ServerNode? Server { get; set; }
}

/// <summary>服务器代理证书记录；续期时旧序列号保留 24 小时过渡。</summary>
public sealed class ServerAgentCertificate
{
    public Guid Id { get; set; }

    public Guid ServerId { get; set; }

    public string Serial { get; set; } = string.Empty;

    public string? PreviousSerial { get; set; }

    public DateTimeOffset? PreviousSerialExpiresAt { get; set; }

    public DateTimeOffset IssuedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public ServerNode? Server { get; set; }
}
