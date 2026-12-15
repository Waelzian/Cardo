using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Apisix;

public sealed partial class ApisixAdminClient
{
    private static (JsonNode? Value, long? ModifiedIndex) ParseSingle(string body)
    {
        var node = JsonNode.Parse(body);
        if (node is not JsonObject root)
        {
            return (node, null);
        }

        var modifiedIndex = ReadLong(root, "modifiedIndex");
        var value = root["value"];
        return (value, modifiedIndex);
    }

    private static List<ApisixObservedResource> ParseList(string kind, string body)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        var results = new List<ApisixObservedResource>();

        if (root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("list", out var list)
            && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                AddItem(kind, item, results);
            }

            return results;
        }

        // 兼容旧版 node 包装：node.nodes 或单个 node。
        if (root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("node", out var nodeElement))
        {
            if (nodeElement.TryGetProperty("nodes", out var nodes) && nodes.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in nodes.EnumerateArray())
                {
                    AddItem(kind, item, results);
                }
            }
            else
            {
                AddItem(kind, nodeElement, results);
            }
        }

        return results;
    }

    private static void AddItem(string kind, JsonElement item, List<ApisixObservedResource> results)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var key = item.TryGetProperty("key", out var keyElement) ? keyElement.GetString() : null;
        var id = key is null ? null : key.Split('/').LastOrDefault();

        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        if (!item.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        long? modifiedIndex = item.TryGetProperty("modifiedIndex", out var modified)
            && modified.TryGetInt64(out var index)
                ? index
                : null;

        var json = JsonNode.Parse(value.GetRawText());
        if (json is not null)
        {
            results.Add(new ApisixObservedResource(kind, id, json, modifiedIndex));
        }
    }

    private static long? TryReadIndex(string body, string property)
    {
        try
        {
            var node = JsonNode.Parse(body);
            return node is JsonObject root ? ReadLong(root, property) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static long? ReadLong(JsonObject root, string property)
    {
        if (root[property] is JsonValue value && value.TryGetValue<long>(out var result))
        {
            return result;
        }

        return null;
    }

    private static string? ParseVersion(string? server)
    {
        if (string.IsNullOrWhiteSpace(server))
        {
            return null;
        }

        var token = server.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return token?.StartsWith("APISIX/", StringComparison.OrdinalIgnoreCase) == true
            ? token["APISIX/".Length..]
            : null;
    }

    private static string Summarize(string body, int statusCode)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return $"Admin API 返回 {statusCode}。";
        }

        var text = body.Trim();
        return text.Length <= MaxErrorLength ? text : text[..MaxErrorLength];
    }
}
