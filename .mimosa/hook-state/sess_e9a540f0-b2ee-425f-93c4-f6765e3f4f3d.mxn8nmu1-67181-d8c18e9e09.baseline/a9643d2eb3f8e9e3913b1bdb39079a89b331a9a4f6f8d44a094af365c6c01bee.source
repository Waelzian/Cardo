namespace Cardo.Data.Entities;

public static class PluginPackSources
{
    public const string Manual = "manual";
    public const string Detected = "detected";
    public const string Builtin = "builtin";

    public static bool IsValid(string value) => value is Manual or Detected or Builtin;
}

public static class PluginPackStatuses
{
    public const string Active = "active";
    public const string Disabled = "disabled";

    public static bool IsValid(string value) => value is Active or Disabled;
}

/// <summary>
/// 插件包逻辑条目：身份与展示信息。具体 schema、位置、加密字段、二进制与签名
/// 存在 <see cref="GatewayPluginPackVersion"/>；当前生效版本由 <see cref="CurrentVersionId"/> 指向。
/// </summary>
public sealed class GatewayPluginPack
{
    public Guid Id { get; set; }

    /// <summary>APISIX 插件名；全局唯一。</summary>
    public string Name { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string? Category { get; set; }

    public string? Description { get; set; }

    public string? DocsUrl { get; set; }

    /// <summary>取值见 <see cref="PluginPackSources"/>。</summary>
    public string Source { get; set; } = PluginPackSources.Manual;

    /// <summary>取值见 <see cref="PluginPackStatuses"/>。</summary>
    public string Status { get; set; } = PluginPackStatuses.Active;

    /// <summary>最新已批准版本；没有已批准版本时为 null。</summary>
    public Guid? CurrentVersionId { get; set; }

    /// <summary>软删除；安装历史仍引用该包。</summary>
    public DateTimeOffset? DeletedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    public GatewayPluginPackVersion? CurrentVersion { get; set; }

    public List<GatewayPluginPackVersion> Versions { get; set; } = [];
}

public static class PluginPackVersionStatuses
{
    public const string Uploaded = "uploaded";
    public const string Approved = "approved";
    public const string Revoked = "revoked";

    public static bool IsValid(string value) => value is Uploaded or Approved or Revoked;
}

public static class PluginPackSignatureStatuses
{
    public const string Unsigned = "unsigned";
    public const string Valid = "valid";

    public static bool IsValid(string value) => value is Unsigned or Valid;
}

/// <summary>
/// 插件包的不可变版本：完整 manifest、加密归档、签名与审批。
/// manifest 是 schema/位置/加密字段/文件清单的唯一来源。
/// </summary>
public sealed class GatewayPluginPackVersion
{
    public Guid Id { get; set; }

    public Guid PackId { get; set; }

    public string Version { get; set; } = string.Empty;

    /// <summary>完整 manifest JSON（含 files/signature；解析时以这里为准）。</summary>
    public string Manifest { get; set; } = "{}";

    /// <summary>加密后的 tar.gz；manifest-only 导入为 null。</summary>
    public byte[]? ArchiveCiphertext { get; set; }

    public string? ArchiveSha256 { get; set; }

    public long? ArchiveSize { get; set; }

    /// <summary>Ed25519 签名 base64；manifest 内 signature.value 的副本。</summary>
    public string? Signature { get; set; }

    public string? SigningKeyId { get; set; }

    /// <summary>取值见 <see cref="PluginPackSignatureStatuses"/>。</summary>
    public string SignatureStatus { get; set; } = PluginPackSignatureStatuses.Unsigned;

    /// <summary>取值见 <see cref="PluginPackVersionStatuses"/>。</summary>
    public string Status { get; set; } = PluginPackVersionStatuses.Uploaded;

    public Guid? UploadedBy { get; set; }

    public DateTimeOffset UploadedAt { get; set; }

    public Guid? ApprovedBy { get; set; }

    public DateTimeOffset? ApprovedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public GatewayPluginPack? Pack { get; set; }
}

/// <summary>Ed25519 公钥注册表；私钥不进入面板。</summary>
public sealed class GatewayPluginSigningKey
{
    public Guid Id { get; set; }

    public string KeyId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Algorithm { get; set; } = "ed25519";

    /// <summary>base64 编码的 32 字节 Ed25519 公钥。</summary>
    public string PublicKey { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? DisabledAt { get; set; }
}

/// <summary>
/// 部署级插件覆盖：在类型化/探测/插件包之上调整展示、位置、加密字段与可用性。
/// Enabled=false 只从目录隐藏，不删除已有路由配置。
/// </summary>
public sealed class GatewayPluginOverride
{
    public Guid DeploymentId { get; set; }

    public string PluginName { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    public string? DisplayName { get; set; }

    public string? Category { get; set; }

    /// <summary>null 表示沿用下层位置；非 null 时不能突破硬规则。</summary>
    public List<string>? Positions { get; set; }

    public string? UiSchema { get; set; }

    /// <summary>在探测/类型化/插件包之外追加的加密字段。</summary>
    public List<string> EncryptFields { get; set; } = [];

    public bool Trusted { get; set; }

    public string? Notes { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? UpdatedBy { get; set; }

    public GatewayDeployment? Deployment { get; set; }
}

public static class UnsafePluginRequestStatuses
{
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
    public const string Expired = "expired";

    public static bool IsValid(string value) => value is Pending or Approved or Rejected or Expired;
}

/// <summary>
/// 不安全插件开关的双人审批请求。发起人与审批人必须是不同用户；
/// 只有 pending 且未超过 24 小时的请求可以审批。
/// </summary>
public sealed class UnsafePluginRequest
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    /// <summary>取值见 <see cref="UnsafePluginRequestStatuses"/>。</summary>
    public string Status { get; set; } = UnsafePluginRequestStatuses.Pending;

    public Guid RequestedBy { get; set; }

    /// <summary>发起时的显示名快照；控制面不再跨库读取身份用户表。</summary>
    public string? RequestedByName { get; set; }

    public DateTimeOffset RequestedAt { get; set; }

    public Guid? ApprovedBy { get; set; }

    /// <summary>审批/处理时的显示名快照。</summary>
    public string? ApprovedByName { get; set; }

    public DateTimeOffset? ApprovedAt { get; set; }

    public string? Note { get; set; }

    public GatewayDeployment? Deployment { get; set; }
}
