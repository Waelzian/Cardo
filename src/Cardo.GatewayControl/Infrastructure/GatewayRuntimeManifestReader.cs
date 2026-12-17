using System.Text.Json;
using Cardo.GatewayControl.Contracts;

namespace Cardo.GatewayControl.Infrastructure;

/// <summary>
/// v2 能力清单 JSON 的宽松解析：解析失败按空能力处理，不抛异常；
/// v1 的 executors[]/publishedPorts 归一为同一模型，保留一个发布周期。
/// </summary>
public static class GatewayRuntimeManifestReader
{
    private static readonly string[] LegacyOperations =
    [
        GatewayRuntimeOperations.PluginInstall,
        GatewayRuntimeOperations.PluginRemove,
        GatewayRuntimeOperations.PluginVerify,
        GatewayRuntimeOperations.ConfigRead,
        GatewayRuntimeOperations.ConfigWrite,
        GatewayRuntimeOperations.ListenersApply,
        GatewayRuntimeOperations.Reload,
        GatewayRuntimeOperations.Restart,
        GatewayRuntimeOperations.MetricsDescribe,
    ];

    public static GatewayRuntimeManifest Parse(string? json)
        => TryParse(json, out var manifest, out _) ? manifest : GatewayRuntimeManifest.Empty;

    public static bool TryParse(
        string? json,
        out GatewayRuntimeManifest manifest,
        out string? error)
    {
        manifest = GatewayRuntimeManifest.Empty;
        error = null;

        if (string.IsNullOrWhiteSpace(json))
        {
            return true;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "manifest_invalid";
                return false;
            }

            var schemaVersion = Integer(root, "schemaVersion") ?? 1;
            var runtimes = schemaVersion >= 2
                ? ParseRuntimes(root)
                : ParseLegacyExecutors(root);

            var portMappings = ParsePortMappings(root);
            if (portMappings.Count == 0 && schemaVersion < 2)
            {
                portMappings = ParseLegacyPorts(root);
            }

            var apisix = Object(root, "apisix");
            var observed = Object(root, "observed");

            manifest = new GatewayRuntimeManifest(
                schemaVersion,
                runtimes,
                apisix is { } apisixNode ? String(apisixNode, "version") : null,
                apisix is { } httpNode ? Strings(httpNode, "httpPlugins") : [],
                apisix is { } streamNode ? Strings(streamNode, "streamPlugins") : [],
                apisix is { } enabledNode && Bool(enabledNode, "streamEnabled") == true,
                portMappings,
                String(root, "configHash")
                ?? (observed is { } observedNode ? String(observedNode, "configHash") : null));
            return true;
        }
        catch (JsonException)
        {
            error = "manifest_invalid";
            return false;
        }
    }

    private static List<GatewayRuntimeCapability> ParseRuntimes(JsonElement root)
    {
        var result = new List<GatewayRuntimeCapability>();

        if (!root.TryGetProperty("runtimes", out var runtimes) || runtimes.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var runtime in runtimes.EnumerateArray())
        {
            if (runtime.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var engine = Object(runtime, "engine");
            var resource = Object(runtime, "resource");
            var paths = Object(runtime, "paths");
            var writable = Object(runtime, "writable");
            var limits = Object(runtime, "limits");
            var range = limits is { } limitsNode ? Integers(limitsNode, "streamListenerRange") : [];

            result.Add(new GatewayRuntimeCapability(
                String(runtime, "kind") ?? string.Empty,
                Bool(runtime, "available") == true,
                String(runtime, "reasonCode"),
                engine is { } engineNode ? String(engineNode, "name") ?? string.Empty : string.Empty,
                engine is { } engineVersion ? String(engineVersion, "version") : null,
                resource is { } resourceNode && Bool(resourceNode, "running") == true,
                resource is { } imageNode ? String(imageNode, "image") : null,
                resource is { } refNode ? String(refNode, "ref") : null,
                paths is { } configNode ? String(configNode, "config") : null,
                paths is { } pluginsNode ? String(pluginsNode, "plugins") : null,
                writable is { } configWritable && Bool(configWritable, "config") == true,
                writable is { } pluginsWritable && Bool(pluginsWritable, "plugins") == true,
                Strings(runtime, "operations"),
                range.Count >= 2 ? range[0] : null,
                range.Count >= 2 ? range[1] : null));
        }

        return result;
    }

    private static List<GatewayRuntimeCapability> ParseLegacyExecutors(JsonElement root)
    {
        var result = new List<GatewayRuntimeCapability>();

        if (!root.TryGetProperty("executors", out var executors) || executors.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var executor in executors.EnumerateArray())
        {
            if (executor.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var available = Bool(executor, "available") == true;
            result.Add(new GatewayRuntimeCapability(
                String(executor, "kind") ?? string.Empty,
                available,
                null,
                String(executor, "kind") ?? string.Empty,
                null,
                available,
                String(executor, "image"),
                String(executor, "container"),
                String(executor, "configPath"),
                String(executor, "pluginsRoot"),
                false,
                false,
                available ? LegacyOperations : [],
                null,
                null));
        }

        return result;
    }

    private static List<GatewayPortMapping> ParsePortMappings(JsonElement root)
    {
        var result = new List<GatewayPortMapping>();
        var observed = Object(root, "observed");
        if (observed is not { } observedNode
            || !observedNode.TryGetProperty("portMappings", out var mappings)
            || mappings.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var mapping in mappings.EnumerateArray())
        {
            if (mapping.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var containerPort = Integer(mapping, "containerPort");
            var hostPort = Integer(mapping, "hostPort");
            if (containerPort is null || hostPort is null)
            {
                continue;
            }

            result.Add(new GatewayPortMapping(
                containerPort.Value,
                String(mapping, "hostIp"),
                hostPort.Value,
                String(mapping, "protocol") ?? "tcp"));
        }

        return result;
    }

    private static List<GatewayPortMapping> ParseLegacyPorts(JsonElement root)
    {
        var result = new List<GatewayPortMapping>();
        if (!root.TryGetProperty("executors", out var executors) || executors.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var executor in executors.EnumerateArray())
        {
            // v1 只上报容器端口；宿主端口按同端口假设，仅用于展示与预检提示。
            foreach (var port in Integers(executor, "publishedPorts"))
            {
                result.Add(new GatewayPortMapping(port, "127.0.0.1", port, "tcp"));
            }
        }
        return result;
    }

    private static JsonElement? Object(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object
            ? value
            : null;

    private static string? String(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool? Bool(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;

    private static int? Integer(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) && value.TryGetInt32(out var parsed)
            ? parsed
            : null;

    private static List<string> Strings(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return value.EnumerateArray()
            .Where(x => x.ValueKind == JsonValueKind.String)
            .Select(x => x.GetString() ?? string.Empty)
            .Where(x => x.Length > 0)
            .ToList();
    }

    private static List<int> Integers(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return value.EnumerateArray()
            .Where(x => x.TryGetInt32(out _))
            .Select(x => x.GetInt32())
            .ToList();
    }
}
