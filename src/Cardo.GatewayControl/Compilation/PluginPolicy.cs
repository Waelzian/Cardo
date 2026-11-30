using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;

namespace Cardo.GatewayControl.Compilation;

public static class PluginSources
{
    public const string Typed = "typed";
    public const string Detected = "detected";
    public const string Pack = "pack";
    public const string Override = "override";
}

/// <summary>
/// 当前生效的插件包版本投影。manifest 是源，投影只用于目录合并与界面展示，
/// 避免 PluginPolicyService 依赖包实体的存储细节。
/// </summary>
public sealed record PluginPackDefinition(
    Guid PackId,
    Guid VersionId,
    string Name,
    string DisplayName,
    string Version,
    string Schema,
    string? MetadataSchema,
    string? UiSchema,
    IReadOnlyList<string> Positions,
    IReadOnlyList<string> EncryptFields,
    string? VersionRange,
    string? DocsUrl,
    string SignatureStatus,
    bool HasArchive);

/// <summary>按部署合并后的插件元数据：类型化定义、探测 schema、插件包与覆盖。</summary>
public sealed record EffectivePlugin(
    string Name,
    PluginDefinition? Definition,
    JsonObject? Schema,
    JsonObject? MetadataSchema,
    IReadOnlyList<string> Positions,
    IReadOnlyList<string> EncryptFields,
    bool Enabled,
    bool Trusted,
    bool Available,
    string Source,
    string? Warning,
    string? AuthPlane = null,
    string? GeneratedBy = null,
    string? RequiresCredentialType = null);

/// <summary>
/// 一次编译/保存使用的插件策略快照。Schema 已按“探测 &gt; 类型化 &gt; 插件包”合并，
/// 加密字段已合并静态表、探测 schema、插件包与覆盖。
/// </summary>
public sealed class PluginPolicySnapshot(
    string identityMode,
    bool unsafePluginsEnabled,
    IReadOnlyDictionary<string, EffectivePlugin> plugins,
    IReadOnlyDictionary<string, JsonObject> httpSchemas,
    IReadOnlyDictionary<string, JsonObject> streamSchemas,
    IReadOnlyDictionary<string, JsonObject> metadataSchemas)
{
    public string IdentityMode { get; } = identityMode;

    public bool UnsafePluginsEnabled { get; } = unsafePluginsEnabled;

    public IReadOnlyDictionary<string, EffectivePlugin> Plugins { get; } = plugins;

    public IReadOnlyDictionary<string, JsonObject> HttpSchemas { get; } = httpSchemas;

    public IReadOnlyDictionary<string, JsonObject> StreamSchemas { get; } = streamSchemas;

    public IReadOnlyDictionary<string, JsonObject> MetadataSchemas { get; } = metadataSchemas;

    public bool UsesCardo => GatewayIdentityModes.UsesCardo(IdentityMode);

    /// <summary>stream 条目使用 stream: 前缀，避免与 HTTP 同名插件的字段集冲突。</summary>
    public EffectivePlugin? Find(string name, string? position = null)
        => position == PluginPositions.Stream
            ? Plugins.GetValueOrDefault(PluginPositions.Stream + ":" + name) ?? Plugins.GetValueOrDefault(name)
            : Plugins.GetValueOrDefault(name);

    public IReadOnlyList<string> Positions(string name, string? position = null)
        => Find(name, position)?.Positions ?? PluginSupport.Positions(name);

    public IReadOnlyList<string> EncryptFieldsFor(string name, string? position = null)
        => Find(name, position)?.EncryptFields ?? [];

    public bool IsUnsafe(string name) => PluginSupport.IsUnsafe(name);
}
