using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mc609.Gateway.Configuration;

/// <summary>
/// 快照载荷。运行时只依赖这一份版本化契约，不读管理表。
/// 载荷不含版本号与时间，保证同一管理状态产生同一 hash。
/// </summary>
public sealed class GatewaySnapshotDocument
{
    public const int CurrentSchemaVersion = 1;

    [JsonPropertyName("routes")]
    public List<GatewaySnapshotRoute> Routes { get; set; } = [];

    [JsonPropertyName("clusters")]
    public List<GatewaySnapshotCluster> Clusters { get; set; } = [];

    [JsonPropertyName("policies")]
    public SortedDictionary<string, GatewaySnapshotPolicy> Policies { get; set; } =
        new(StringComparer.Ordinal);
}

public sealed class GatewaySnapshotRoute
{
    [JsonPropertyName("routeId")]
    public string RouteId { get; set; } = string.Empty;

    [JsonPropertyName("clusterId")]
    public string ClusterId { get; set; } = string.Empty;

    [JsonPropertyName("order")]
    public int Order { get; set; }

    [JsonPropertyName("match")]
    public GatewaySnapshotMatch Match { get; set; } = new();

    [JsonPropertyName("transforms")]
    public List<Dictionary<string, string>> Transforms { get; set; } = [];

    [JsonPropertyName("metadata")]
    public SortedDictionary<string, string> Metadata { get; set; } = new(StringComparer.Ordinal);
}

public sealed class GatewaySnapshotMatch
{
    [JsonPropertyName("hosts")]
    public List<string> Hosts { get; set; } = [];

    [JsonPropertyName("path")]
    public string? Path { get; set; }

    [JsonPropertyName("methods")]
    public List<string> Methods { get; set; } = [];
}

public sealed class GatewaySnapshotCluster
{
    [JsonPropertyName("clusterId")]
    public string ClusterId { get; set; } = string.Empty;

    [JsonPropertyName("loadBalancingPolicy")]
    public string LoadBalancingPolicy { get; set; } = "RoundRobin";

    [JsonPropertyName("destinations")]
    public SortedDictionary<string, GatewaySnapshotDestination> Destinations { get; set; } =
        new(StringComparer.Ordinal);

    [JsonPropertyName("metadata")]
    public SortedDictionary<string, string> Metadata { get; set; } = new(StringComparer.Ordinal);
}

public sealed class GatewaySnapshotDestination
{
    [JsonPropertyName("address")]
    public string Address { get; set; } = string.Empty;

    [JsonPropertyName("host")]
    public string? Host { get; set; }

    [JsonPropertyName("metadata")]
    public SortedDictionary<string, string> Metadata { get; set; } = new(StringComparer.Ordinal);
}

public sealed record GatewaySnapshotPolicy(
    [property: JsonPropertyName("protection")] string Protection,
    [property: JsonPropertyName("resource")] string? Resource,
    [property: JsonPropertyName("requiredScopes")] List<string> RequiredScopes,
    [property: JsonPropertyName("stripAuthorization")] bool StripAuthorization);

public static class GatewaySnapshotJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
    };

    public static string Serialize(GatewaySnapshotDocument document)
        => JsonSerializer.Serialize(document, Options);

    public static GatewaySnapshotDocument Deserialize(string payload)
        => JsonSerializer.Deserialize<GatewaySnapshotDocument>(payload, Options)
           ?? throw new InvalidOperationException("快照载荷为空。");

    /// <summary>载荷的确定性 SHA-256；列表与字典在编译时已排序。</summary>
    public static string ComputeHash(GatewaySnapshotDocument document)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Serialize(document))))
            .ToLowerInvariant();
}
