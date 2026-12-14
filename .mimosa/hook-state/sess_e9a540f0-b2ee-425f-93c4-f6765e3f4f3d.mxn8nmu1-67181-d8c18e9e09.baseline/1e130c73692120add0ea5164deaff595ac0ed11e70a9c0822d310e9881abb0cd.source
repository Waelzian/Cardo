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

/// <summary>点路径写入与脱敏。路径形如 key、certs[0]、plugins.key-auth.key。</summary>
public static class SecretPaths
{
    public static void Set(JsonNode root, string path, string value)
    {
        var segments = Parse(path);
        JsonNode current = root;

        for (var i = 0; i < segments.Count; i++)
        {
            var segment = segments[i];
            var last = i == segments.Count - 1;

            if (segment.Index is { } index)
            {
                if (current is not JsonArray array)
                {
                    throw new InvalidOperationException($"路径 {path} 的父节点不是数组。");
                }

                while (array.Count <= index)
                {
                    array.Add(null);
                }

                if (last)
                {
                    array[index] = JsonValue.Create(value);
                    return;
                }

                if (array[index] is null)
                {
                    array[index] = segments[i + 1].Index is null ? new JsonObject() : new JsonArray();
                }

                current = array[index]!;
                continue;
            }

            if (current is not JsonObject obj)
            {
                throw new InvalidOperationException($"路径 {path} 的父节点不是对象。");
            }

            if (last)
            {
                obj[segment.Name] = JsonValue.Create(value);
                return;
            }

            if (obj[segment.Name] is null)
            {
                obj[segment.Name] = segments[i + 1].Index is null ? new JsonObject() : new JsonArray();
            }

            current = obj[segment.Name]!;
        }
    }

    /// <summary>缺失路径视为已清除，不抛异常（clearPluginSecrets 可指向不存在的字段）。</summary>
    public static bool TryRemove(JsonNode root, string path)
    {
        try
        {
            Remove(root, path);
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    public static void Remove(JsonNode root, string path)
    {
        var segments = Parse(path);
        JsonNode current = root;

        for (var i = 0; i < segments.Count - 1; i++)
        {
            var segment = segments[i];

            current = segment.Index is { } index
                ? (current as JsonArray)?[index] ?? throw new InvalidOperationException($"路径 {path} 不存在。")
                : (current as JsonObject)?[segment.Name] ?? throw new InvalidOperationException($"路径 {path} 不存在。");
        }

        var last = segments[^1];

        if (last.Index is { } lastIndex)
        {
            (current as JsonArray)?.RemoveAt(lastIndex);
            return;
        }

        (current as JsonObject)?.Remove(last.Name);
    }

    /// <summary>按 encrypt_fields 的点路径把值替换为占位符，供 API 回显与观测入库。</summary>
    public static void Redact(
        JsonObject root,
        IEnumerable<string> paths,
        string placeholder = "__cardo_secret__")
    {
        foreach (var path in paths)
        {
            try
            {
                Set(root, path, placeholder);
            }
            catch (InvalidOperationException)
            {
                // 字段不存在时无需脱敏。
            }
        }
    }

    /// <summary>递归检测未解析的密钥占位符；命中时禁止把 body 发给数据面。</summary>
    public static bool ContainsMarker(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                return obj.Any(pair => ContainsMarker(pair.Value));
            case JsonArray array:
                return array.Any(ContainsMarker);
            case JsonValue value:
                return value.TryGetValue<string>(out var text)
                       && text is SecretMarker.Generic or "__cardo_secret_ref__";
            default:
                return false;
        }
    }

    public static string? Read(JsonNode root, string path)
    {
        var segments = Parse(path);
        JsonNode? current = root;
        foreach (var segment in segments)
        {
            current = segment.Index is { } index
                ? (current as JsonArray)?[index]
                : (current as JsonObject)?[segment.Name];

            if (current is null)
            {
                return null;
            }
        }

        return current is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    }

    private static IReadOnlyList<Segment> Parse(string path)
    {
        var result = new List<Segment>();
        var name = new StringBuilder();

        for (var i = 0; i < path.Length; i++)
        {
            var ch = path[i];

            if (ch == '.')
            {
                if (name.Length > 0)
                {
                    result.Add(new Segment(name.ToString(), null));
                    name.Clear();
                }

                continue;
            }

            if (ch == '[')
            {
                if (name.Length > 0)
                {
                    result.Add(new Segment(name.ToString(), null));
                    name.Clear();
                }

                var end = path.IndexOf(']', i);
                if (end < 0 || !int.TryParse(path[(i + 1)..end], out var index))
                {
                    throw new InvalidOperationException($"密钥路径 {path} 不合法。");
                }

                result.Add(new Segment(string.Empty, index));
                i = end;
                continue;
            }

            name.Append(ch);
        }

        if (name.Length > 0)
        {
            result.Add(new Segment(name.ToString(), null));
        }

        return result;
    }

    private sealed record Segment(string Name, int? Index);
}
