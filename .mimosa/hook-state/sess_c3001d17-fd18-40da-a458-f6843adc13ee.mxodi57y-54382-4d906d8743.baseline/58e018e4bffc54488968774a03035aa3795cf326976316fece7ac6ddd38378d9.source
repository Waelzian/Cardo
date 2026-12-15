using System.Text.Json.Nodes;
using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Compilation;

/// <summary>补丁可作用的 kind、保护字段与已知顶层字段。</summary>
public static class PatchRules
{
    /// <summary>补丁可作用的受管 kind；原生资源与其他 kind 不接受补丁。</summary>
    private static readonly HashSet<string> PatchableKinds =
    [
        SnapshotResourceKinds.Route,
        SnapshotResourceKinds.StreamRoute,
        SnapshotResourceKinds.Upstream,
        SnapshotResourceKinds.Ssl,
        SnapshotResourceKinds.Consumer,
        SnapshotResourceKinds.ConsumerGroup,
        SnapshotResourceKinds.GlobalRule,
        SnapshotResourceKinds.PluginMetadata,
    ];

    /// <summary>所有 kind 都不能覆盖的顶层字段。</summary>
    private static readonly HashSet<string> CommonProtected =
    [
        "id", "labels", "upstream_id", "create_time", "update_time",
    ];

    /// <summary>由身份链路、分流与路径重写生成的插件实例不可覆盖。</summary>
    private static readonly HashSet<string> ProtectedPlugins =
    [
        "cardo-auth", "forward-auth", "key-auth", "consumer-restriction", "traffic-split", "proxy-rewrite",
    ];

    private static readonly Dictionary<string, HashSet<string>> KindProtected = new(StringComparer.Ordinal)
    {
        [SnapshotResourceKinds.Route] = ["upstream", "script", "script_id", "filter_func"],
        [SnapshotResourceKinds.StreamRoute] = ["upstream", "script", "script_id", "filter_func"],
        [SnapshotResourceKinds.Ssl] = ["cert", "key", "keys", "snis", "type", "status"],
        [SnapshotResourceKinds.Consumer] = ["username"],
        [SnapshotResourceKinds.PluginMetadata] = ["metadata"],
    };

    /// <summary>APISIX 3.21 各资源已知的顶层键；未知键只提示，最终以 schema/validate 为准。</summary>
    private static readonly Dictionary<string, HashSet<string>> KnownKeys = new(StringComparer.Ordinal)
    {
        [SnapshotResourceKinds.Route] = new([
            "id", "uri", "uris", "name", "desc", "methods", "host", "hosts", "remote_addr",
            "remote_addrs", "vars", "filter_func", "script", "plugins", "plugin_config_id",
            "upstream", "upstream_id", "service_id", "timeout", "priority", "status", "labels",
            "enable_websocket", "create_time", "update_time",
        ], StringComparer.Ordinal),
        [SnapshotResourceKinds.StreamRoute] = new([
            "id", "name", "desc", "server_addr", "server_port", "remote_addr", "sni", "snis",
            "protocol", "plugins", "plugin_config_id", "upstream", "upstream_id", "service_id",
            "tls_passthrough", "priority", "labels", "create_time", "update_time",
        ], StringComparer.Ordinal),
        [SnapshotResourceKinds.Upstream] = new([
            "id", "name", "desc", "type", "nodes", "hash_on", "key", "scheme", "retries",
            "retry_timeout", "timeout", "pass_host", "upstream_host", "tls", "keepalive_pool",
            "checks", "warm_up_conf", "labels", "discovery_type", "service_name",
            "discovery_args", "create_time", "update_time",
        ], StringComparer.Ordinal),
        [SnapshotResourceKinds.Ssl] = new([
            "id", "cert", "key", "certs", "keys", "snis", "client", "type", "status",
            "ssl_protocols", "labels", "desc", "create_time", "update_time",
        ], StringComparer.Ordinal),
        [SnapshotResourceKinds.Consumer] = new([
            "username", "desc", "plugins", "group_id", "labels", "create_time", "update_time",
        ], StringComparer.Ordinal),
        [SnapshotResourceKinds.ConsumerGroup] = new([
            "id", "name", "desc", "plugins", "labels", "create_time", "update_time",
        ], StringComparer.Ordinal),
        [SnapshotResourceKinds.GlobalRule] = new([
            "id", "plugins", "labels", "create_time", "update_time",
        ], StringComparer.Ordinal),
        [SnapshotResourceKinds.PluginMetadata] = new([
            "id", "metadata", "create_time", "update_time",
        ], StringComparer.Ordinal),
    };

    public static bool IsPatchable(string kind) => PatchableKinds.Contains(kind);

    public static HashSet<string>? KnownKeysFor(string kind) => KnownKeys.GetValueOrDefault(kind);

    public static bool ValidateStructure(
        CompileContext context,
        string kind,
        string resourceId,
        JsonObject patch)
    {
        var protectedKeys = new HashSet<string>(CommonProtected, StringComparer.Ordinal);

        if (KindProtected.TryGetValue(kind, out var extra))
        {
            protectedKeys.UnionWith(extra);
        }

        foreach (var key in patch.Select(x => x.Key))
        {
            if (protectedKeys.Contains(key))
            {
                context.Block(
                    "patch_protected_field",
                    $"补丁不能覆盖 {kind} 的保护字段 {key}。",
                    kind,
                    resourceId);
                return false;
            }
        }

        if (patch["plugins"] is JsonObject plugins)
        {
            var blocked = plugins.Select(x => x.Key).FirstOrDefault(ProtectedPlugins.Contains);

            if (blocked is not null)
            {
                context.Block(
                    "patch_protected_field",
                    $"补丁不能覆盖系统插件 plugins.{blocked}；请使用插件表单或在原生资源中配置。",
                    kind,
                    resourceId);
                return false;
            }
        }

        return true;
    }
}
