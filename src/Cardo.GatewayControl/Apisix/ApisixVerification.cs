using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Apisix;

/// <summary>
/// 读回比较采用“期望字段子集匹配”：只比较控制面板负责的字段，
/// 忽略 APISIX 默认展开、createdIndex/modifiedIndex 与时间戳。
/// </summary>
public static class ApisixVerification
{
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
                    if (!actualObject.TryGetPropertyValue(pair.Key, out var actualValue)
                        || actualValue is null
                        || pair.Value is null
                        || !Matches(pair.Value, actualValue))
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
