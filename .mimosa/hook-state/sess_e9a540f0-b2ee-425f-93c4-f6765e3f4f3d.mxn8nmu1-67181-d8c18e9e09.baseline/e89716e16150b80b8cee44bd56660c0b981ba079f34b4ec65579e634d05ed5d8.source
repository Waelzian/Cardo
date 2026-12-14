using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Declarative;

/// <summary>声明式文档的分区、顺序与快照 kind 映射；格式见 ADR-0036。</summary>
public static class DeclarativeFormat
{
    public const string Format = "cardo.apisix-declarative";
    public const int Version = 1;
    public const string SecretMarker = "__cardo_secret_ref__";
    public const long MaxBytes = 8 * 1024 * 1024;

    /// <summary>APISIX 原生分区顺序，与快照应用顺序一致。</summary>
    public static readonly string[] Sections =
    [
        "protos",
        "services",
        "plugin_configs",
        "ssls",
        "upstreams",
        "consumer_groups",
        "consumers",
        "routes",
        "stream_routes",
        "plugin_metadata",
        "global_rules",
    ];

    /// <summary>受管 kind：只能由业务模型编译，声明式导入只做比对与冲突报告。</summary>
    public static readonly HashSet<string> ManagedSections = new(StringComparer.Ordinal)
    {
        "ssls",
        "upstreams",
        "consumer_groups",
        "consumers",
        "routes",
        "stream_routes",
        "plugin_metadata",
        "global_rules",
    };

    /// <summary>可采纳为原生资源的分区与 Cardo 原生 kind 的对应。</summary>
    public static readonly IReadOnlyDictionary<string, string> NativeSections =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["services"] = NativeResourceKinds.Service,
            ["plugin_configs"] = NativeResourceKinds.PluginConfig,
            ["protos"] = NativeResourceKinds.Proto,
        };

    public static string? SectionForSnapshotKind(string kind) => kind switch
    {
        SnapshotResourceKinds.Proto => "protos",
        SnapshotResourceKinds.Service => "services",
        SnapshotResourceKinds.PluginConfig => "plugin_configs",
        SnapshotResourceKinds.Ssl => "ssls",
        SnapshotResourceKinds.Upstream => "upstreams",
        SnapshotResourceKinds.ConsumerGroup => "consumer_groups",
        SnapshotResourceKinds.Consumer => "consumers",
        SnapshotResourceKinds.Route => "routes",
        SnapshotResourceKinds.StreamRoute => "stream_routes",
        SnapshotResourceKinds.PluginMetadata => "plugin_metadata",
        SnapshotResourceKinds.GlobalRule => "global_rules",
        _ => null,
    };

    public static string? SnapshotKindForSection(string section) => section switch
    {
        "protos" => SnapshotResourceKinds.Proto,
        "services" => SnapshotResourceKinds.Service,
        "plugin_configs" => SnapshotResourceKinds.PluginConfig,
        "ssls" => SnapshotResourceKinds.Ssl,
        "upstreams" => SnapshotResourceKinds.Upstream,
        "consumer_groups" => SnapshotResourceKinds.ConsumerGroup,
        "consumers" => SnapshotResourceKinds.Consumer,
        "routes" => SnapshotResourceKinds.Route,
        "stream_routes" => SnapshotResourceKinds.StreamRoute,
        "plugin_metadata" => SnapshotResourceKinds.PluginMetadata,
        "global_rules" => SnapshotResourceKinds.GlobalRule,
        _ => null,
    };
}
