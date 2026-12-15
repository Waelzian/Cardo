using System.Text;
using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Compilation;

/// <summary>点路径写入与脱敏。路径形如 key、certs[0]、plugins.key-auth.key。</summary>
public static class SecretPaths
{
    public static void Set(JsonNode root, string path, string value)
    {
        var segments = Parse(path);
        JsonNode current = root;

        for (var i = 0; i < segments.Count; i++)
        {
            var segment = segments[i];
            var last = i == segments.Count - 1;

            if (segment.Index is { } index)
            {
                if (current is not JsonArray array)
                {
                    throw new InvalidOperationException($"路径 {path} 的父节点不是数组。");
                }

                while (array.Count <= index)
                {
                    array.Add(null);
                }

                if (last)
                {
                    array[index] = JsonValue.Create(value);
                    return;
                }

                if (array[index] is null)
                {
                    array[index] = segments[i + 1].Index is null ? new JsonObject() : new JsonArray();
                }

                current = array[index]!;
                continue;
            }

            if (current is not JsonObject obj)
            {
                throw new InvalidOperationException($"路径 {path} 的父节点不是对象。");
            }

            if (last)
            {
                obj[segment.Name] = JsonValue.Create(value);
                return;
            }

            if (obj[segment.Name] is null)
            {
                obj[segment.Name] = segments[i + 1].Index is null ? new JsonObject() : new JsonArray();
            }

            current = obj[segment.Name]!;
        }
    }

    /// <summary>缺失路径视为已清除，不抛异常（clearPluginSecrets 可指向不存在的字段）。</summary>
    public static bool TryRemove(JsonNode root, string path)
    {
        try
        {
            Remove(root, path);
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    public static void Remove(JsonNode root, string path)
    {
        var segments = Parse(path);
        JsonNode current = root;

        for (var i = 0; i < segments.Count - 1; i++)
        {
            var segment = segments[i];

            current = segment.Index is { } index
                ? (current as JsonArray)?[index] ?? throw new InvalidOperationException($"路径 {path} 不存在。")
                : (current as JsonObject)?[segment.Name] ?? throw new InvalidOperationException($"路径 {path} 不存在。");
        }

        var last = segments[^1];

        if (last.Index is { } lastIndex)
        {
            (current as JsonArray)?.RemoveAt(lastIndex);
            return;
        }

        (current as JsonObject)?.Remove(last.Name);
    }

    /// <summary>按 encrypt_fields 的点路径把值替换为占位符，供 API 回显与观测入库。</summary>
    public static void Redact(
        JsonObject root,
        IEnumerable<string> paths,
        string placeholder = "__cardo_secret__")
    {
        foreach (var path in paths)
        {
            try
            {
                Set(root, path, placeholder);
            }
            catch (InvalidOperationException)
            {
                // 字段不存在时无需脱敏。
            }
        }
    }

    /// <summary>递归检测未解析的密钥占位符；命中时禁止把 body 发给数据面。</summary>
    public static bool ContainsMarker(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                return obj.Any(pair => ContainsMarker(pair.Value));
            case JsonArray array:
                return array.Any(ContainsMarker);
            case JsonValue value:
                return value.TryGetValue<string>(out var text)
                       && text is SecretMarker.Generic or "__cardo_secret_ref__";
            default:
                return false;
        }
    }

    public static string? Read(JsonNode root, string path)
    {
        var segments = Parse(path);
        JsonNode? current = root;
        foreach (var segment in segments)
        {
            current = segment.Index is { } index
                ? (current as JsonArray)?[index]
                : (current as JsonObject)?[segment.Name];

            if (current is null)
            {
                return null;
            }
        }

        return current is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    }

    private static IReadOnlyList<Segment> Parse(string path)
    {
        var result = new List<Segment>();
        var name = new StringBuilder();

        for (var i = 0; i < path.Length; i++)
        {
            var ch = path[i];

            if (ch == '.')
            {
                if (name.Length > 0)
                {
                    result.Add(new Segment(name.ToString(), null));
                    name.Clear();
                }

                continue;
            }

            if (ch == '[')
            {
                if (name.Length > 0)
                {
                    result.Add(new Segment(name.ToString(), null));
                    name.Clear();
                }

                var end = path.IndexOf(']', i);
                if (end < 0 || !int.TryParse(path[(i + 1)..end], out var index))
                {
                    throw new InvalidOperationException($"密钥路径 {path} 不合法。");
                }

                result.Add(new Segment(string.Empty, index));
                i = end;
                continue;
            }

            name.Append(ch);
        }

        if (name.Length > 0)
        {
            result.Add(new Segment(name.ToString(), null));
        }

        return result;
    }

    private sealed record Segment(string Name, int? Index);
}
