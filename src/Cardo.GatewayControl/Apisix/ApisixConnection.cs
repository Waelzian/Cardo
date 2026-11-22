using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Apisix;

/// <summary>一个网关部署的 Admin API 连接参数。key 只在进程内使用，不写日志。</summary>
public sealed record ApisixConnection(string AdminUrl, string AdminKey, string ViewerKey);

public static class ApisixResourceKinds
{
    public const string Upstream = "upstreams";
    public const string Route = "routes";

    /// <summary>Admin API 中的复数路径段。</summary>
    public static string Path(string kind) => kind switch
    {
        Upstream or "upstream" => "upstreams",
        Route or "route" => "routes",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知的 APISIX 资源类型。"),
    };

    /// <summary>schema 校验端点使用与 Admin API 相同的复数资源名。</summary>
    public static string SchemaName(string kind) => Path(kind);
}

public sealed record ApisixProbeResult(
    bool Reachable,
    int? StatusCode,
    long LatencyMs,
    string? Server,
    string? Version,
    string? Error);

public sealed record ApisixCallResult(bool Ok, int StatusCode, string? Error);

public sealed record ApisixWriteResult(bool Ok, int StatusCode, string? Error, long? ModifiedIndex);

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
