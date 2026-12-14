namespace Cardo.Data.Entities;

public static class NativeResourceKinds
{
    public const string Service = "service";
    public const string PluginConfig = "plugin_config";
    public const string Proto = "proto";

    public static bool IsValid(string value) => value is Service or PluginConfig or Proto;

    public static IReadOnlyList<string> All => [Service, PluginConfig, Proto];
}

/// <summary>
/// 受管资源上的原生字段补丁：编译时深度合并进 APISIX body，保护字段不可覆盖。
/// 与原生资源同一套发布/快照链路，但补丁本身不产生资源。
/// </summary>
public sealed class GatewayResourcePatch
{
    public Guid DeploymentId { get; set; }

    /// <summary>受管资源的 kind，取值见 <see cref="SnapshotResourceKinds"/>。</summary>
    public string Kind { get; set; } = string.Empty;

    public string ResourceId { get; set; } = string.Empty;

    /// <summary>JSON 对象；null 表示删除该键。</summary>
    public string Patch { get; set; } = "{}";

    public Guid? UpdatedBy { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public GatewayDeployment? Deployment { get; set; }
}

public static class NativeResourceSources
{
    public const string Manual = "manual";
    public const string Imported = "imported";
}

/// <summary>
/// 原生托管资源（第一期限定 service / plugin_config / proto）。
/// body 中的密钥字段已替换为占位符，明文密文在 <see cref="GatewayNativeResourceSecret"/>。
/// </summary>
public sealed class GatewayNativeResource
{
    public Guid Id { get; set; }

    public Guid DeploymentId { get; set; }

    /// <summary>取值见 <see cref="NativeResourceKinds"/>。</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>APISIX 资源 ID；部署内 (kind, id) 唯一。</summary>
    public string ResourceId { get; set; } = string.Empty;

    /// <summary>脱敏后的资源正文；apply 时按密钥表还原。</summary>
    public string Body { get; set; } = "{}";

    public string Hash { get; set; } = string.Empty;

    /// <summary>依赖列表 [{kind,id}]，由引用字段推导。</summary>
    public string Dependencies { get; set; } = "[]";

    public bool Enabled { get; set; } = true;

    /// <summary>取值见 <see cref="NativeResourceSources"/>；区分手工新建与从数据面导入。</summary>
    public string Source { get; set; } = NativeResourceSources.Manual;

    public Guid? CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public GatewayDeployment? Deployment { get; set; }

    public List<GatewayNativeResourceSecret> Secrets { get; set; } = [];
}

/// <summary>原生资源 body 内密钥字段的密文；路径形如 plugins.jwt-auth.secret。</summary>
public sealed class GatewayNativeResourceSecret
{
    public Guid Id { get; set; }

    public Guid NativeResourceId { get; set; }

    public string FieldPath { get; set; } = string.Empty;

    public string Ciphertext { get; set; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; set; }

    public GatewayNativeResource? Resource { get; set; }
}
