using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using YamlDotNet.Serialization;

namespace Cardo.Apps.Infrastructure;

/// <summary>manifest 解析与规范化 JSON。签名和哈希都基于规范化 JSON（对象键排序）。</summary>
public static class AppPackageManifestParser
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Converters =
        {
            new FlexibleBoolConverter(),
            new FlexibleInt32Converter(),
            new FlexibleInt64Converter(),
            new FlexibleDoubleConverter(),
            new FlexibleStringConverter(),
        },
    };

    private static readonly JsonSerializerOptions IndentedOptions = new(JsonOptions)
    {
        WriteIndented = true,
    };

    /// <summary>接受 JSON 或 YAML 文本，返回强类型 manifest。</summary>
    public static AppPackageManifest Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidOperationException("manifest 不能为空。");
        }

        var trimmed = text.TrimStart();
        string json;
        if (trimmed.StartsWith('{'))
        {
            json = text;
        }
        else
        {
            var yaml = new DeserializerBuilder().Build().Deserialize<object>(text);
            json = JsonSerializer.Serialize(yaml, JsonOptions);
        }

        AppPackageManifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<AppPackageManifest>(json, JsonOptions)
                       ?? throw new InvalidOperationException("manifest 解析结果为空。");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"manifest 不是合法的应用包定义：{ex.Message}", ex);
        }

        NormalizeNullStructures(manifest);
        return manifest;
    }

    /// <summary>
    /// 严格字段校验需要看到可报告的字段错误；显式 null 对象/数组先折叠为空结构，
    /// 避免在 validator 中触发 NullReferenceException 变成 500。
    /// </summary>
    private static void NormalizeNullStructures(AppPackageManifest manifest)
    {
        manifest.Metadata ??= new AppManifestMetadata();
        manifest.Spec ??= new AppManifestSpec();

        var metadata = manifest.Metadata;
        metadata.Slug ??= string.Empty;
        metadata.Name ??= string.Empty;
        metadata.Version ??= string.Empty;
        if (metadata.Gateway is { } gateway)
        {
            gateway.AdminPort ??= string.Empty;
            gateway.DataPlanePort ??= string.Empty;
            gateway.AdminKeyParameter ??= string.Empty;
            gateway.ViewerKeyParameter ??= string.Empty;
            gateway.Runtime ??= new AppManifestGatewayRuntime();
            gateway.Agent ??= new AppManifestGatewayAgent();
        }

        var spec = manifest.Spec;
        spec.Runtime ??= string.Empty;
        spec.Containers ??= [];
        spec.Processes ??= [];
        spec.Parameters ??= [];
        spec.DependsOn ??= [];
        spec.Constraints ??= new AppManifestConstraints();
        spec.Hooks ??= new AppManifestHooks();
        spec.Constraints.Os ??= string.Empty;
        spec.Constraints.Arch ??= [];
        spec.Constraints.Tags ??= [];
        spec.Hooks.PostStart ??= [];
        spec.Hooks.PreStop ??= [];

        foreach (var container in spec.Containers)
        {
            container.Name ??= string.Empty;
            container.Image ??= string.Empty;
            container.Command ??= [];
            container.Args ??= [];
            container.Env ??= [];
            container.Ports ??= [];
            container.Volumes ??= [];
            container.Binds ??= [];
            container.Files ??= [];
            container.Networks ??= [];
            container.ExtraHosts ??= [];
            container.Ulimits ??= [];
            container.PostStart ??= [];
            container.PreStop ??= [];
            foreach (var env in container.Env)
            {
                env.Name ??= string.Empty;
            }

            foreach (var port in container.Ports)
            {
                port.Name ??= string.Empty;
                port.Protocol ??= string.Empty;
            }

            foreach (var volume in container.Volumes)
            {
                volume.Name ??= string.Empty;
                volume.ContainerPath ??= string.Empty;
            }

            foreach (var bind in container.Binds)
            {
                bind.Source ??= string.Empty;
                bind.ContainerPath ??= string.Empty;
            }

            foreach (var file in container.Files)
            {
                file.Path ??= string.Empty;
                file.Content ??= string.Empty;
            }

            foreach (var ulimit in container.Ulimits)
            {
                ulimit.Name ??= string.Empty;
            }

            if (container.Registry is { } registry)
            {
                registry.Server ??= null;
                registry.Username ??= null;
            }

            if (container.HealthCheck is { } health)
            {
                health.Type ??= string.Empty;
                health.Command ??= [];
            }
        }

        foreach (var process in spec.Processes)
        {
            process.Name ??= string.Empty;
            process.Command ??= string.Empty;
            process.RestartPolicy ??= string.Empty;
            process.Args ??= [];
            process.Env ??= [];
            process.Files ??= [];
            process.Ports ??= [];
            process.After ??= [];
            process.Requires ??= [];
            process.ReadWritePaths ??= [];
            process.DataDirs ??= [];
            process.Artifacts ??= [];
            process.LogMode ??= string.Empty;
            foreach (var env in process.Env)
            {
                env.Name ??= string.Empty;
            }

            foreach (var port in process.Ports)
            {
                port.Name ??= string.Empty;
                port.Protocol ??= string.Empty;
            }

            foreach (var file in process.Files)
            {
                file.Path ??= string.Empty;
                file.Content ??= string.Empty;
            }

            foreach (var artifact in process.Artifacts)
            {
                artifact.Arch ??= string.Empty;
                artifact.Url ??= string.Empty;
                artifact.Sha256 ??= string.Empty;
            }

            if (process.HealthCheck is { } health)
            {
                health.Type ??= string.Empty;
                health.Command ??= [];
            }
        }

        foreach (var parameter in spec.Parameters)
        {
            parameter.Key ??= string.Empty;
            parameter.Label ??= string.Empty;
            parameter.Type ??= string.Empty;
        }
    }

    /// <summary>规范化 JSON：对象键按 Ordinal 排序，去掉 null 与空白差异。</summary>
    public static string Canonicalize(AppPackageManifest manifest)
        => Canonicalize(JsonSerializer.SerializeToNode(manifest, JsonOptions)!);

    public static string Canonicalize(JsonNode node)
    {
        var builder = new StringBuilder();
        Write(node, builder);
        return builder.ToString();
    }

    public static string ToIndentedJson(AppPackageManifest manifest)
        => JsonSerializer.Serialize(manifest, IndentedOptions);

    private static void Write(JsonNode? node, StringBuilder builder)
    {
        switch (node)
        {
            case null:
                builder.Append("null");
                break;
            case JsonObject obj:
                builder.Append('{');
                var first = true;
                foreach (var pair in obj.OrderBy(x => x.Key, StringComparer.Ordinal))
                {
                    if (pair.Value is null)
                    {
                        continue;
                    }

                    if (!first)
                    {
                        builder.Append(',');
                    }

                    first = false;
                    builder.Append(JsonSerializer.Serialize(pair.Key));
                    builder.Append(':');
                    Write(pair.Value, builder);
                }

                builder.Append('}');
                break;
            case JsonArray array:
                builder.Append('[');
                for (var i = 0; i < array.Count; i++)
                {
                    if (i > 0)
                    {
                        builder.Append(',');
                    }

                    Write(array[i], builder);
                }

                builder.Append(']');
                break;
            default:
                builder.Append(node.ToJsonString(JsonOptions));
                break;
        }
    }
}
