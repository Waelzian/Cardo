using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Apisix;

/// <summary>一个网关部署的 Admin API 连接参数。key 只在进程内使用，不写日志。</summary>
public sealed record ApisixConnection(string AdminUrl, string AdminKey, string ViewerKey);

public static class ApisixResourceKinds
{
    public const string Upstream = "upstreams";
    public const string Route = "routes";
    public const string StreamRoute = "stream_routes";
    public const string Ssl = "ssls";
    public const string Consumer = "consumers";
    public const string Credential = "credentials";
    public const string ConsumerGroup = "consumer_groups";
    public const string GlobalRule = "global_rules";
    public const string PluginMetadata = "plugin_metadata";
    public const string Service = "services";
    public const string PluginConfig = "plugin_configs";
    public const string Proto = "protos";

    /// <summary>Admin API 中的路径段。credential 的 resourceId 是 username/credentialId。</summary>
    public static string Path(string kind, string? resourceId = null) => kind switch
    {
        Upstream or "upstream" => "upstreams",
        Route or "route" => "routes",
        StreamRoute or "stream_route" => "stream_routes",
        Ssl or "ssl" => "ssls",
        Consumer or "consumer" => "consumers",
        ConsumerGroup or "consumer_group" => "consumer_groups",
        GlobalRule or "global_rule" => "global_rules",
        PluginMetadata or "plugin_metadata" => "plugin_metadata",
        Service or "service" => "services",
        PluginConfig or "plugin_config" => "plugin_configs",
        Proto or "proto" => "protos",
        Credential or "credential" => CredentialPath(resourceId),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知的 APISIX 资源类型。"),
    };

    /// <summary>schema 校验端点使用与 Admin API 相同的资源名。</summary>
    public static string SchemaName(string kind) => kind switch
    {
        Credential or "credential" => "consumers",
        _ => Path(kind),
    };

    /// <summary>单个资源在 Admin API 中的相对路径。</summary>
    public static string ResourcePath(string kind, string resourceId)
        => kind is Credential or "credential"
            ? Path(kind, resourceId)
            : $"{Path(kind)}/{Uri.EscapeDataString(resourceId)}";

    /// <summary>该 kind 是否有顶层路径，可直接按 resourceId 删除；凭据需 username/credentialId 两级。</summary>
    public static bool PathSafe(string kind)
        => kind is Upstream or Route or StreamRoute or Ssl or Consumer or ConsumerGroup
            or GlobalRule or PluginMetadata or Service or PluginConfig or Proto
            or "upstream" or "route" or "stream_route" or "ssl" or "consumer"
            or "consumer_group" or "global_rule" or "plugin_metadata" or "service" or "plugin_config" or "proto";

    private static string CredentialPath(string? resourceId)
    {
        var parts = resourceId?.Split('/', 2) ?? [];
        if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(resourceId),
                resourceId,
                "凭据资源标识必须是 username/credentialId。");
        }

        return $"consumers/{Uri.EscapeDataString(parts[0])}/credentials/{Uri.EscapeDataString(parts[1])}";
    }
}

/// <summary>探测失败原因；调用方据此区分未授权、超时、不可达与服务端错误。</summary>
public enum ApisixProbeErrorKind
{
    None,
    Unauthorized,
    Timeout,
    Unreachable,
    ServerError,
}

public sealed record ApisixProbeResult(
    bool Reachable,
    int? StatusCode,
    long LatencyMs,
    string? Server,
    string? Version,
    string? Error,
    ApisixProbeErrorKind ErrorKind = ApisixProbeErrorKind.None);

public sealed record ApisixCallResult(bool Ok, int StatusCode, string? Error);

/// <summary>写操作结果分类：明确成功、明确拒绝、结果未知（超时/5xx/连接中断）。</summary>
public enum ApisixWriteOutcome
{
    Ok,
    Rejected,
    Unknown,
}

public sealed record ApisixWriteResult(
    bool Ok,
    int StatusCode,
    string? Error,
    long? ModifiedIndex,
    ApisixWriteOutcome Outcome = ApisixWriteOutcome.Ok);

public sealed record ApisixResourceRead(
    bool Ok,
    int StatusCode,
    JsonNode? Value,
    long? ModifiedIndex,
    string? Error);

public sealed record ApisixObservedResource(
    string Kind,
    string ResourceId,
    JsonNode Value,
    long? ModifiedIndex);

/// <summary>插件目录条目：schema 本体，以及探测到的 metadata_schema / consumer_schema。</summary>
public sealed record ApisixPluginSchemaEntry(
    string Name,
    JsonObject Schema,
    JsonObject? MetadataSchema,
    JsonObject? ConsumerSchema = null)
{
    public bool HasMetadataSchema => MetadataSchema is not null;
}
