using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.GatewayControl.Compilation;
using Cardo.Shared;

namespace Cardo.GatewayControl.Services;

/// <summary>按环境切片合并 Baseline：保留其他环境已生效配置，只替换目标环境与允许的全局项。</summary>
internal static class GatewayScopedBaselineMerger
{
    private static readonly string[] GlobalProperties =
    [
        "globalPlugins",
        "pluginMetadata",
        "resourcePatches",
        "nativeResources",
    ];

    public static string Merge(
        string? appliedBaselineJson,
        string envBaselineJson,
        Guid targetEnvironmentId,
        bool includeGlobal)
    {
        if (string.IsNullOrWhiteSpace(appliedBaselineJson))
        {
            return envBaselineJson;
        }

        var applied = ParseObject(appliedBaselineJson);
        var current = ParseObject(envBaselineJson);
        var merged = new JsonObject();

        var envRoutes = ExtractIds(current["routes"] as JsonArray);
        var envClusters = ExtractIds(current["clusters"] as JsonArray);
        var envConsumers = ExtractIds(current["consumers"] as JsonArray);

        var otherApps = FilterOtherEnv(applied["applications"] as JsonArray, targetEnvironmentId);
        var otherRoutes = FilterOtherEnv(applied["routes"] as JsonArray, targetEnvironmentId);
        var otherClusters = FilterOtherEnv(applied["clusters"] as JsonArray, targetEnvironmentId);
        var otherCerts = FilterOtherEnv(applied["certificates"] as JsonArray, targetEnvironmentId);
        var otherConsumers = FilterOtherEnv(applied["consumers"] as JsonArray, targetEnvironmentId);
        var otherGroups = FilterOtherEnv(applied["consumerGroups"] as JsonArray, targetEnvironmentId);

        var otherRouteIds = ExtractIds(otherRoutes);
        var otherClusterIds = ExtractIds(otherClusters);
        var otherConsumerIds = ExtractIds(otherConsumers);

        merged["applications"] = Combine(otherApps, current["applications"] as JsonArray);
        merged["routes"] = Combine(otherRoutes, current["routes"] as JsonArray);
        merged["bindings"] = Combine(
            FilterByParent(applied["bindings"] as JsonArray, "routeId", otherRouteIds),
            FilterByParent(current["bindings"] as JsonArray, "routeId", envRoutes));
        merged["clusters"] = Combine(otherClusters, current["clusters"] as JsonArray);
        merged["destinations"] = Combine(
            FilterByParent(applied["destinations"] as JsonArray, "clusterId", otherClusterIds),
            FilterByParent(current["destinations"] as JsonArray, "clusterId", envClusters));
        merged["certificates"] = Combine(otherCerts, current["certificates"] as JsonArray);
        merged["consumers"] = Combine(otherConsumers, current["consumers"] as JsonArray);
        merged["consumerGroups"] = Combine(otherGroups, current["consumerGroups"] as JsonArray);
        merged["credentials"] = Combine(
            FilterByParent(applied["credentials"] as JsonArray, "consumerId", otherConsumerIds),
            FilterByParent(current["credentials"] as JsonArray, "consumerId", envConsumers));

        foreach (var globalProp in GlobalProperties)
        {
            var source = includeGlobal ? current[globalProp] : applied[globalProp] ?? current[globalProp];
            merged[globalProp] = CloneArray(source as JsonArray);
        }

        return ResourceNormalizer.Serialize(merged);
    }

    private static List<JsonObject> FilterOtherEnv(JsonArray? items, Guid targetEnvId)
    {
        if (items is null)
        {
            return [];
        }

        var target = targetEnvId.ToString();
        var defaultEnv = WorkspaceDefaults.DefaultEnvironmentId.ToString();
        return items
            .OfType<JsonObject>()
            .Where(item =>
            {
                var itemEnv = item["environmentId"]?.GetValue<string>() ?? defaultEnv;
                return !string.Equals(itemEnv, target, StringComparison.OrdinalIgnoreCase);
            })
            .Select(item => (JsonObject)item.DeepClone())
            .ToList();
    }

    private static List<JsonObject> FilterByParent(
        JsonArray? items,
        string parentProperty,
        HashSet<string> allowedParentIds)
    {
        if (items is null || allowedParentIds.Count == 0)
        {
            return [];
        }

        return items
            .OfType<JsonObject>()
            .Where(item => item[parentProperty]?.GetValue<string>() is { } id && allowedParentIds.Contains(id))
            .Select(item => (JsonObject)item.DeepClone())
            .ToList();
    }

    private static HashSet<string> ExtractIds(IEnumerable<JsonNode?>? items)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (items is null)
        {
            return ids;
        }

        foreach (var obj in items.OfType<JsonObject>())
        {
            if (obj["id"]?.GetValue<string>() is { Length: > 0 } id)
            {
                ids.Add(id);
            }
        }

        return ids;
    }

    private static JsonArray Combine(IEnumerable<JsonObject> left, IEnumerable<JsonNode?>? right)
    {
        var result = new JsonArray();
        foreach (var item in left)
        {
            result.Add(item);
        }

        if (right is not null)
        {
            foreach (var item in right.OfType<JsonObject>())
            {
                result.Add(item.DeepClone());
            }
        }

        return result;
    }

    private static JsonArray CloneArray(JsonArray? items)
    {
        var result = new JsonArray();
        if (items is null)
        {
            return result;
        }

        foreach (var item in items.OfType<JsonObject>())
        {
            result.Add(item.DeepClone());
        }

        return result;
    }

    private static JsonObject ParseObject(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
