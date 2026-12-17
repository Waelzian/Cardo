using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Apisix;

/// <summary>
/// 读回比较采用“期望字段子集匹配”：只比较控制面板负责的字段，
/// 忽略 APISIX 默认展开、createdIndex/modifiedIndex 与时间戳。
/// </summary>
public static class ApisixVerification
{
    /// <summary>
    /// 受管字段比较：子集值一致，且受管资源的顶层字段与插件结构没有被额外保留的旧字段。
    /// 这样删除字段或插件也能被识别为变更，而 APISIX 的 create_time 等元数据被忽略。
    /// </summary>
    public static bool MatchesManaged(JsonNode expected, JsonNode actual)
    {
        if (!Matches(expected, actual))
        {
            return false;
        }

        if (expected is not JsonObject expectedObject || actual is not JsonObject actualObject)
        {
            return true;
        }

        foreach (var key in actualObject.Select(x => x.Key))
        {
            if (key is "create_time" or "update_time" or "modifiedIndex" or "createdIndex")
            {
                continue;
            }

            if (!expectedObject.ContainsKey(key))
            {
                return false;
            }
        }

        if (expectedObject["plugins"] is JsonObject expectedPlugins
            && actualObject["plugins"] is JsonObject actualPlugins)
        {
            return HasSameShape(expectedPlugins, actualPlugins);
        }

        return true;
    }

    public static bool Matches(JsonNode expected, JsonNode actual)
    {
        switch (expected)
        {
            case JsonObject expectedObject:
                if (actual is not JsonObject actualObject)
                {
                    return false;
                }

                foreach (var pair in expectedObject)
                {
                    if (!actualObject.TryGetPropertyValue(pair.Key, out var actualValue))
                    {
                        return false;
                    }

                    if (pair.Value is null)
                    {
                        if (actualValue is not null)
                        {
                            return false;
                        }

                        continue;
                    }

                    if (actualValue is null || !Matches(pair.Value, actualValue))
                    {
                        return false;
                    }
                }

                return true;
            case JsonArray expectedArray:
                if (actual is not JsonArray actualArray)
                {
                    return false;
                }

                if (expectedArray.Count != actualArray.Count)
                {
                    return false;
                }

                for (var i = 0; i < expectedArray.Count; i++)
                {
                    if (expectedArray[i] is not { } expectedItem
                        || actualArray[i] is not { } actualItem
                        || !Matches(expectedItem, actualItem))
                    {
                        return false;
                    }
                }

                return true;
            default:
                return ScalarEquals(expected, actual);
        }
    }

    private static bool HasSameShape(JsonNode? expected, JsonNode? actual)
    {
        if (expected is JsonObject expectedObject)
        {
            if (actual is not JsonObject actualObject)
            {
                return false;
            }

            var expectedKeys = expectedObject.Select(x => x.Key).OrderBy(x => x, StringComparer.Ordinal).ToList();
            var actualKeys = actualObject.Select(x => x.Key).OrderBy(x => x, StringComparer.Ordinal).ToList();

            return expectedKeys.SequenceEqual(actualKeys, StringComparer.Ordinal)
                   && expectedObject.All(pair => HasSameShape(pair.Value, actualObject[pair.Key]));
        }

        if (expected is JsonArray expectedArray)
        {
            if (actual is not JsonArray actualArray || expectedArray.Count != actualArray.Count)
            {
                return false;
            }

            for (var i = 0; i < expectedArray.Count; i++)
            {
                if (!HasSameShape(expectedArray[i], actualArray[i]))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool ScalarEquals(JsonNode expected, JsonNode actual)
    {
        if (JsonNode.DeepEquals(expected, actual))
        {
            return true;
        }

        return TryDecimal(expected, out var left)
               && TryDecimal(actual, out var right)
               && left == right;
    }

    private static bool TryDecimal(JsonNode node, out decimal value)
    {
        value = 0;

        if (node is not JsonValue jsonValue)
        {
            return false;
        }

        if (jsonValue.TryGetValue<decimal>(out value))
        {
            return true;
        }

        if (jsonValue.TryGetValue<double>(out var number))
        {
            value = (decimal)number;
            return true;
        }

        return false;
    }
}
