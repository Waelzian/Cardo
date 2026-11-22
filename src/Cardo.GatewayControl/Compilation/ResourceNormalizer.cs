using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 规范化 JSON：对象键排序、省略 null、集合语义数组排序后再序列化。
/// 显示名、描述与时间戳不进入 APISIX body，因此不参与 hash。
/// </summary>
public static class ResourceNormalizer
{
    private static readonly HashSet<string> SortedArrayPaths = new(StringComparer.Ordinal)
    {
        "hosts",
        "methods",
        "plugins.cors.allow_origins",
        "plugins.cors.allow_methods",
        "plugins.cors.allow_headers",
        "plugins.cors.expose_headers",
        "plugins.proxy-rewrite.headers.remove",
        "plugins.api-breaker.unhealthy.http_statuses",
        "plugins.api-breaker.healthy.http_statuses",
        "checks.active.healthy.http_statuses",
        "checks.active.unhealthy.http_statuses",
    };

    public static JsonNode Normalize(JsonNode node)
    {
        var result = NormalizeNode(node, "");
        return result ?? new JsonObject();
    }

    public static string Serialize(JsonNode node)
        => Normalize(node).ToJsonString();

    public static string Hash(JsonNode node)
        => HashText(Serialize(node));

    public static string HashText(string text)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    private static JsonNode? NormalizeNode(JsonNode? node, string path)
    {
        switch (node)
        {
            case null:
                return null;
            case JsonObject obj:
            {
                var result = new JsonObject();
                foreach (var pair in obj.OrderBy(x => x.Key, StringComparer.Ordinal))
                {
                    var childPath = path.Length == 0 ? pair.Key : $"{path}.{pair.Key}";
                    var value = NormalizeNode(pair.Value, childPath);
                    if (value is not null)
                    {
                        result[pair.Key] = value;
                    }
                }

                return result;
            }
            case JsonArray array:
            {
                var items = array.Select((item, index) => NormalizeNode(item, $"{path}[{index}]"))
                    .Where(x => x is not null)
                    .ToList();

                if (SortedArrayPaths.Contains(path) || path.EndsWith(".http_statuses", StringComparison.Ordinal))
                {
                    items = items
                        .OrderBy(x => x!.ToJsonString(), StringComparer.Ordinal)
                        .ToList();
                }

                var result = new JsonArray();
                foreach (var item in items)
                {
                    result.Add(item);
                }

                return result;
            }
            default:
                return node.DeepClone();
        }
    }
}
