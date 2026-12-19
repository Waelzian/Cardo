using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;

namespace Cardo.GatewayControl.Services;

/// <summary>变更集计算：按资源集合求增删改，并递归输出字段级差异，供面板直接渲染。</summary>
internal static class ChangesetDiffer
{
    private static readonly (string Kind, string Property, string NameProperty)[] Collections =
    [
        ("application", "applications", "name"),
        ("certificateBinding", "certificates", "name"),
        ("consumerGroup", "consumerGroups", "name"),
        ("consumer", "consumers", "username"),
        ("credential", "credentials", "keyPrefix"),
        ("upstream", "clusters", "name"),
        ("destination", "destinations", "host"),
        ("route", "routes", "name"),
        ("routeBinding", "bindings", "id"),
        ("globalPlugin", "globalPlugins", "name"),
        ("pluginMetadata", "pluginMetadata", "plugin"),
        ("nativeResource", "nativeResources", "resourceId"),
        ("resourcePatch", "resourcePatches", "resourceId"),
    ];

    public static List<ChangesetItem> Diff(string beforeJson, string afterJson)
    {
        var before = Parse(beforeJson);
        var after = Parse(afterJson);
        Normalize(before);
        Normalize(after);
        var beforeHasPluginMetadata = before.ContainsKey("pluginMetadata");

        var items = new List<ChangesetItem>();

        foreach (var (kind, property, nameProperty) in Collections)
        {
            // 历史 baseline 没有 pluginMetadata；避免升级后首轮把全部元数据报成新增。
            if (kind == "pluginMetadata" && !beforeHasPluginMetadata)
            {
                continue;
            }

            var left = Map(before, property);
            var right = Map(after, property);

            foreach (var pair in right)
            {
                var name = ReadName(pair.Value, nameProperty);

                if (!left.TryGetValue(pair.Key, out var previous))
                {
                    items.Add(new ChangesetItem(
                        kind, pair.Key, name, "added", [],
                        null, pair.Value?.DeepClone()));
                }
                else if (!JsonNode.DeepEquals(previous, pair.Value))
                {
                    items.Add(new ChangesetItem(
                        kind, pair.Key, name, "modified",
                        CompareFields(previous, pair.Value),
                        previous?.DeepClone(),
                        pair.Value?.DeepClone()));
                }
            }

            foreach (var pair in left.Where(x => !right.ContainsKey(x.Key)))
            {
                items.Add(new ChangesetItem(
                    kind, pair.Key, ReadName(pair.Value, nameProperty), "removed", [],
                    pair.Value?.DeepClone(), null));
            }
        }

        return items
            .OrderBy(x => KindOrder(x.Kind))
            .ThenBy(x => x.Name, StringComparer.Ordinal)
            .ToList();
    }

    private static IReadOnlyList<ChangesetFieldChange> CompareFields(JsonNode? before, JsonNode? after)
    {
        var changes = new List<ChangesetFieldChange>();
        Collect(before, after, string.Empty, changes);
        return changes;
    }

    private static void Collect(
        JsonNode? before,
        JsonNode? after,
        string path,
        List<ChangesetFieldChange> changes)
    {
        if (JsonNode.DeepEquals(before, after))
        {
            return;
        }

        if (before is JsonObject left && after is JsonObject right)
        {
            foreach (var key in right.Select(x => x.Key).Concat(left.Select(x => x.Key)).Distinct(StringComparer.Ordinal))
            {
                var childPath = path.Length == 0 ? key : $"{path}.{key}";
                left.TryGetPropertyValue(key, out var previous);
                right.TryGetPropertyValue(key, out var current);

                if (previous is null && !left.ContainsKey(key))
                {
                    if (current is null && !right.ContainsKey(key))
                    {
                        continue;
                    }
                    changes.Add(new ChangesetFieldChange(childPath, "added", null, current?.DeepClone()));
                    continue;
                }

                if (current is null && !right.ContainsKey(key))
                {
                    changes.Add(new ChangesetFieldChange(childPath, "removed", previous?.DeepClone(), null));
                    continue;
                }

                Collect(previous, current, childPath, changes);
            }
            return;
        }

        if (before is JsonArray leftArray && after is JsonArray rightArray)
        {
            var length = Math.Max(leftArray.Count, rightArray.Count);
            for (var index = 0; index < length; index += 1)
            {
                var childPath = $"{path}[{index}]";
                var previous = index < leftArray.Count ? leftArray[index] : null;
                var current = index < rightArray.Count ? rightArray[index] : null;

                if (index >= leftArray.Count)
                {
                    changes.Add(new ChangesetFieldChange(childPath, "added", null, current?.DeepClone()));
                    continue;
                }

                if (index >= rightArray.Count)
                {
                    changes.Add(new ChangesetFieldChange(childPath, "removed", previous?.DeepClone(), null));
                    continue;
                }

                Collect(previous, current, childPath, changes);
            }
            return;
        }

        changes.Add(new ChangesetFieldChange(
            path.Length == 0 ? "(value)" : path,
            "modified",
            before?.DeepClone(),
            after?.DeepClone()));
    }

    private static int KindOrder(string kind) => kind switch
    {
        "application" => 0,
        "certificateBinding" => 1,
        "consumerGroup" => 2,
        "consumer" => 3,
        "credential" => 4,
        "upstream" => 5,
        "destination" => 6,
        "route" => 7,
        "routeBinding" => 8,
        "globalPlugin" => 9,
        "pluginMetadata" => 10,
        "nativeResource" => 11,
        "resourcePatch" => 12,
        _ => 13,
    };

    /// <summary>
    /// 历史 baseline 的双向规范化：证书状态/有效期与凭据撤销/过期属于系统噪声，
    /// 不应在升级后产生一轮伪变更。
    /// </summary>
    private static void Normalize(JsonObject root)
    {
        if (root["certificates"] is JsonArray certificates)
        {
            foreach (var item in certificates.OfType<JsonObject>())
            {
                item.Remove("status");
                item.Remove("expiresAt");
            }
        }

        if (root["credentials"] is JsonArray credentials)
        {
            foreach (var item in credentials.OfType<JsonObject>().ToList())
            {
                if (item["revokedAt"] is not null) { credentials.Remove(item); continue; }
                item.Remove("expiresAt");
                item.Remove("revokedAt");

                // 旧 baseline 只有 keyPrefix，没有 type/config/secretPrefix；与当前形状对齐。
                item["type"] ??= "key-auth";
                item["config"] ??= new JsonObject();
                item["secretPrefix"] ??= item["keyPrefix"]?.DeepClone();
                item.Remove("keyPrefix");
                if (item["identifier"] is null) item.Remove("identifier");
            }
        }

        // 旧 baseline 把匿名访问存为 public；与当前 anonymous 视为同一状态，避免伪变更。
        if (root["routes"] is JsonArray routes)
        {
            foreach (var item in routes.OfType<JsonObject>())
            {
                if (RouteProtections.Normalize(item["protection"]?.GetValue<string>())
                    is { Length: > 0 } protection)
                {
                    item["protection"] = protection;
                }
            }
        }

        // id 仅用于索引；旧 baseline 没有该字段，不能参与内容比较。
        if (root["pluginMetadata"] is JsonArray metadata)
        {
            foreach (var item in metadata.OfType<JsonObject>())
            {
                item.Remove("id");
            }
        }
    }

    private static JsonObject Parse(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject ?? [];
        }
        catch (System.Text.Json.JsonException)
        {
            return [];
        }
    }

    private static Dictionary<string, JsonNode?> Map(JsonObject root, string property)
    {
        var result = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);

        if (root[property] is not JsonArray array)
        {
            return result;
        }

        foreach (var item in array.OfType<JsonObject>())
        {
            // 旧 baseline 的 pluginMetadata 只有 plugin 字段，没有 id；原生资源/补丁用 resourceId 作键。
            var id = item["id"]?.GetValue<string>()
                     ?? item["plugin"]?.GetValue<string>()
                     ?? item["resourceId"]?.GetValue<string>();
            if (id is not null)
            {
                result[id] = item;
            }
        }

        return result;
    }

    private static string ReadName(JsonNode? node, string property)
    {
        if (node is not JsonObject obj)
        {
            return string.Empty;
        }

        if (property == "host")
        {
            var host = obj["host"]?.GetValue<string>() ?? string.Empty;
            var port = obj["port"]?.GetValue<int>() ?? 0;
            return $"{host}:{port}";
        }

        var value = obj[property]?.GetValue<string>();
        if (string.IsNullOrEmpty(value) && property == "keyPrefix")
        {
            value = obj["secretPrefix"]?.GetValue<string>();
        }

        return value ?? string.Empty;
    }
}
