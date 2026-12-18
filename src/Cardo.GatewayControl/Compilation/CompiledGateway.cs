using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Cardo.Certificates.Abstractions;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.Shared;

namespace Cardo.GatewayControl.Compilation;

public sealed record GatewayCompileInput(
    Guid DeploymentId,
    string GatewayName,
    string IdentityMode,
    bool UnsafePluginsEnabled,
    bool CertificatePushEnabled,
    CardoAuthOptions CardoAuth,
    GatewayLogOptions LogPipeline,
    IReadOnlyList<GatewayApplication> Applications,
    IReadOnlyList<GatewayRoute> Routes,
    IReadOnlyList<GatewayRouteConsumerBinding> Bindings,
    IReadOnlyList<GatewayUpstreamCluster> Clusters,
    IReadOnlyList<GatewayCertificateBinding> CertificateBindings,
    IReadOnlyDictionary<Guid, CertificateDescriptor> Certificates,
    IReadOnlyDictionary<Guid, IReadOnlyList<CertificatePairMaterial>> CertificateMaterials,
    IReadOnlyList<GatewayConsumer> Consumers,
    IReadOnlyList<GatewayConsumerGroup> ConsumerGroups,
    IReadOnlyList<GatewayConsumerCredential> Credentials,
    IReadOnlyDictionary<Guid, IReadOnlyDictionary<string, string>> CredentialSecrets,
    GatewayGlobalPlugin? GlobalPlugins,
    IReadOnlyList<GatewayPluginMetadata> PluginMetadata,
    IReadOnlyDictionary<string, JsonObject> MetadataSchemas,
    IReadOnlyDictionary<string, CatalogResource> Resources,
    IReadOnlyDictionary<string, JsonObject> PluginSchemas,
    IReadOnlyDictionary<string, JsonObject> StreamPluginSchemas,
    IReadOnlyDictionary<string, string> PluginSecrets,
    PluginPolicySnapshot Policy,
    bool NativeResourcesEnabled,
    IReadOnlyList<GatewayResourcePatch> ResourcePatches,
    IReadOnlyList<GatewayNativeResource> NativeResources,
    IReadOnlyDictionary<Guid, IReadOnlyList<NativeSecretValue>> NativeSecrets,
    DateTimeOffset Now);

/// <summary>原生资源密文解密后的值；编译期合并为 CompiledSecret。</summary>
public sealed record NativeSecretValue(string FieldPath, string Value);

/// <summary>编译期产生的密钥；只进入 snapshot_secrets，不进入快照 body。</summary>
public sealed record CompiledSecret(string Kind, string ResourceId, string FieldPath, string Value)
{
    public string Fingerprint => SecretMarker.Fingerprint(Value);
}

/// <summary>密钥占位符：body 与观测只保留指纹，不保留明文。</summary>
public static class SecretMarker
{
    public const string Prefix = "__cardo_secret__:";

    /// <summary>无法读回明文的插件密钥使用通用占位符；fingerprint 仍进入资源 hash。</summary>
    public const string Generic = "__cardo_secret__";

    public static string For(string value) => Prefix + Fingerprint(value);

    public static string Fingerprint(string value)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    public static bool IsMarker(string? value)
        => value?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    /// <summary>带指纹或通用占位符都算占位符；补偿前不允许把占位符写回数据面。</summary>
    public static bool IsAnyMarker(string? value)
        => value is not null
           && (value.StartsWith(Prefix, StringComparison.Ordinal)
               || string.Equals(value, Generic, StringComparison.Ordinal));

    public static string FingerprintOf(string marker)
        => marker.StartsWith(Prefix, StringComparison.Ordinal) ? marker[Prefix.Length..] : string.Empty;

    public static bool Matches(string marker, string plaintext)
        => IsMarker(marker)
           && string.Equals(FingerprintOf(marker), Fingerprint(plaintext), StringComparison.Ordinal);
}

public sealed record ResourceDependency(string Kind, string Id);

public sealed record CompiledResource(
    string Kind,
    string ResourceId,
    JsonObject Body,
    string Hash,
    IReadOnlyList<CompiledSecret> Secrets,
    IReadOnlyList<ResourceDependency> Dependencies)
{
    /// <summary>apply 用的完整 body；明文只在内存中短暂存在。</summary>
    public JsonObject RuntimeBody()
    {
        var body = (JsonObject)Body.DeepClone();

        foreach (var secret in Secrets)
        {
            SecretPaths.Set(body, secret.FieldPath, secret.Value);
        }

        return body;
    }
}

public sealed record CompiledRoutePolicy(
    string RouteId,
    string Protection,
    string? ResourceIdentifier,
    IReadOnlyDictionary<string, IReadOnlyList<string>> MethodScopes);

public sealed record CompileIssue(
    string Code,
    string Message,
    string? Kind = null,
    string? ResourceId = null,
    string? ResourceName = null);

public sealed record CompiledGateway(
    IReadOnlyList<CompiledResource> Resources,
    IReadOnlyList<CompiledRoutePolicy> Policies,
    string Baseline,
    string Hash,
    IReadOnlyList<CompileIssue> Blocking,
    IReadOnlyList<string> Warnings)
{
    public bool CanPublish => Blocking.Count == 0;

    public IReadOnlyList<CompiledResource> AllResources => Resources;

    public IReadOnlyList<CompiledResource> Upstreams
        => Resources.Where(x => x.Kind == SnapshotResourceKinds.Upstream).ToList();

    public IReadOnlyList<CompiledResource> Routes
        => Resources
            .Where(x => x.Kind is SnapshotResourceKinds.Route or SnapshotResourceKinds.StreamRoute)
            .ToList();
}
