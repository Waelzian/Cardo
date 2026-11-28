namespace Cardo.Data.Entities;

public static class SnapshotResourceKinds
{
    public const string Upstream = "upstream";
    public const string Route = "route";
    public const string StreamRoute = "stream_route";
    public const string Ssl = "ssl";
    public const string Consumer = "consumer";
    public const string Credential = "credential";
    public const string ConsumerGroup = "consumer_group";
    public const string GlobalRule = "global_rule";
    public const string PluginMetadata = "plugin_metadata";
    public const string Service = "service";
    public const string PluginConfig = "plugin_config";
    public const string Proto = "proto";

    public static bool IsValid(string value)
        => value is Upstream or Route or StreamRoute or Ssl or Consumer or Credential or ConsumerGroup or GlobalRule or PluginMetadata
            or Service or PluginConfig or Proto;

    /// <summary>资源在快照与应用顺序中的位置；删除按逆序。</summary>
    public static int Order(string value) => value switch
    {
        PluginMetadata => -1,
        Proto => 0,
        Ssl => 1,
        Upstream => 2,
        Service => 3,
        PluginConfig => 4,
        ConsumerGroup => 5,
        Consumer => 6,
        Credential => 7,
        Route => 8,
        StreamRoute => 8,
        GlobalRule => 9,
        _ => 99,
    };
}

/// <summary>快照内的单个 APISIX 资源请求体（密文字段已替换为占位符）。</summary>
public sealed class SnapshotResource
{
    public Guid SnapshotId { get; set; }

    /// <summary>取值见 <see cref="SnapshotResourceKinds"/>。</summary>
    public string Kind { get; set; } = string.Empty;

    public string ResourceId { get; set; } = string.Empty;

    public string Body { get; set; } = "{}";

    public string Hash { get; set; } = string.Empty;

    /// <summary>依赖列表 [{kind,id}]。</summary>
    public string Dependencies { get; set; } = "[]";

    public ConfigSnapshot? Snapshot { get; set; }
}
