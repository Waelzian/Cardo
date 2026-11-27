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
/// 插件包（Phase 2 只存 manifest 元数据，不存二进制）：部署无关的插件 schema、
/// 位置、加密字段、元数据 schema 与展示信息。安装/签名/回滚在 Phase 4。
/// </summary>
public sealed class GatewayPluginPack
{
    public Guid Id { get; set; }

    /// <summary>APISIX 插件名；全局唯一。</summary>
    public string Name { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;

    public string? Category { get; set; }

    public string? Description { get; set; }

    /// <summary>插件实例 JSON Schema。</summary>
    public string Schema { get; set; } = "{}";

    /// <summary>plugin_metadata JSON Schema；无则为 null。</summary>
    public string? MetadataSchema { get; set; }

    /// <summary>可选的 UI 提示：order 与 fields 的 label/help。</summary>
    public string? UiSchema { get; set; }

    /// <summary>route / global / consumer_group / stream。</summary>
    public List<string> Positions { get; set; } = [];

    /// <summary>点路径加密字段；与探测 schema 的 encrypt_fields 合并。</summary>
    public List<string> EncryptFields { get; set; } = [];

    /// <summary>APISIX 版本范围说明；仅展示与告警，不参与解析。</summary>
    public string? VersionRange { get; set; }

    public string? DocsUrl { get; set; }

    /// <summary>取值见 <see cref="PluginPackSources"/>。</summary>
    public string Source { get; set; } = PluginPackSources.Manual;

    /// <summary>取值见 <see cref="PluginPackStatuses"/>。</summary>
    public string Status { get; set; } = PluginPackStatuses.Active;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public Guid? CreatedBy { get; set; }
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

    public DateTimeOffset RequestedAt { get; set; }

    public Guid? ApprovedBy { get; set; }

    public DateTimeOffset? ApprovedAt { get; set; }

    public string? Note { get; set; }

    public GatewayDeployment? Deployment { get; set; }
}
