using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Models;

/// <summary>路由路径项；type 取值见 <see cref="RoutePathTypes"/>。</summary>
public sealed record RoutePathSpec(string Value, string Type);

/// <summary>结构化匹配条件。subject 形如 header:x-api-version / query:debug / cookie:sid / uri / remote_addr / method。</summary>
public sealed record RouteConditionSpec(string Subject, string Operator, IReadOnlyList<string> Values);

public sealed record TrafficSplitTargetSpec(Guid ClusterId, int Weight);

public sealed record TrafficSplitRuleSpec(
    IReadOnlyList<RouteConditionSpec> Conditions,
    IReadOnlyList<TrafficSplitTargetSpec> Targets);

public sealed record TrafficSplitSpec(IReadOnlyList<TrafficSplitRuleSpec> Rules)
{
    public static TrafficSplitSpec Empty { get; } = new([]);
}

/// <summary>api_key 路由的绑定：消费者组或消费者列表，二选一。</summary>
public sealed record ConsumerBindingSpec(string Mode, IReadOnlyList<Guid> ConsumerIds, Guid? ConsumerGroupId);

/// <summary>路由 JSON 字段的解析与序列化。损坏的 JSON 由调用方转成业务错误。</summary>
public static class RouteModelJson
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static IReadOnlyList<RoutePathSpec> ParsePaths(string json)
        => Deserialize<List<RoutePathSpec>>(json, [])
            .Where(x => x is not null)
            .ToList();

    public static string SerializePaths(IEnumerable<RoutePathSpec> paths)
        => JsonSerializer.Serialize(paths.ToList(), JsonOptions);

    public static IReadOnlyList<RouteConditionSpec> ParseConditions(string json)
        => Deserialize<List<RouteConditionSpec>>(json, [])
            .Select(x => new RouteConditionSpec(x.Subject, x.Operator, x.Values ?? []))
            .ToList();

    public static string SerializeConditions(IEnumerable<RouteConditionSpec> conditions)
        => JsonSerializer.Serialize(conditions.ToList(), JsonOptions);

    public static TrafficSplitSpec ParseTrafficSplit(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return TrafficSplitSpec.Empty;
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<TrafficSplitSpec>(json, JsonOptions);
            return parsed is null
                ? TrafficSplitSpec.Empty
                : new TrafficSplitSpec((parsed.Rules ?? [])
                    .Select(rule => new TrafficSplitRuleSpec(
                        rule.Conditions ?? [],
                        rule.Targets ?? []))
                    .ToList());
        }
        catch (JsonException)
        {
            return TrafficSplitSpec.Empty;
        }
    }

    public static string SerializeTrafficSplit(TrafficSplitSpec spec)
        => JsonSerializer.Serialize(spec, JsonOptions);

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> ParseMethodScopes(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(json, JsonOptions);
            return parsed is null
                ? new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
                : parsed.ToDictionary(
                    x => x.Key,
                    x => (IReadOnlyList<string>)x.Value,
                    StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public static string SerializeMethodScopes(IReadOnlyDictionary<string, IReadOnlyList<string>> scopes)
        => JsonSerializer.Serialize(
            scopes.ToDictionary(x => x.Key, x => x.Value.ToList(), StringComparer.OrdinalIgnoreCase),
            JsonOptions);

    /// <summary>用户插件 JSON 的解析；保持 JsonObject 便于按插件 schema 脱敏。</summary>
    public static JsonObject ParsePlugins(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonNode.Parse(json) as JsonObject ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static T Deserialize<T>(string json, T fallback)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return fallback;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions) ?? fallback;
        }
        catch (JsonException)
        {
            return fallback;
        }
    }
}
