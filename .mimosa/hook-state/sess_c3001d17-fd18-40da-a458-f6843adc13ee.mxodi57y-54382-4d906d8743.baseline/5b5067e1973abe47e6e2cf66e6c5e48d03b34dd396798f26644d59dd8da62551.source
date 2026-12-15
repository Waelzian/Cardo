using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 路由持久化 JSON 字段校验。字段损坏时不能静默降级为空：
/// 发布前阻断，读取时返回明确错误，避免分流/Scope/插件被悄悄丢弃。
/// </summary>
public static class RouteModelValidation
{
    public static IReadOnlyList<string> InvalidFields(GatewayRoute route)
    {
        var invalid = new List<string>();

        CheckArray(route.Paths, "paths", invalid);
        CheckArray(route.Vars, "vars", invalid);
        CheckObject(route.MethodScopes, "methodScopes", invalid);
        CheckObject(route.Plugins, "plugins", invalid);
        CheckObject(route.TrafficSplit, "trafficSplit", invalid);

        return invalid;
    }

    public static void EnsureValid(GatewayRoute route)
    {
        var invalid = InvalidFields(route);

        if (invalid.Count > 0)
        {
            throw Cardo.Shared.Abstractions.BusinessErrorException.Conflict(
                "stored_configuration_invalid",
                $"路由 {route.Name} 的字段 {string.Join("、", invalid)} JSON 损坏；请修复后再操作。");
        }
    }

    private static void CheckArray(string json, string field, List<string> invalid)
    {
        if (!TryParse(json, field, invalid, out var node))
        {
            return;
        }

        if (node is not JsonArray)
        {
            invalid.Add(field);
        }
    }

    private static void CheckObject(string json, string field, List<string> invalid)
    {
        if (!TryParse(json, field, invalid, out var node))
        {
            return;
        }

        if (node is not JsonObject)
        {
            invalid.Add(field);
        }
    }

    private static bool TryParse(string json, string field, List<string> invalid, out JsonNode? node)
    {
        node = null;

        if (string.IsNullOrWhiteSpace(json))
        {
            invalid.Add(field);
            return false;
        }

        try
        {
            node = JsonNode.Parse(json);
            return true;
        }
        catch (JsonException)
        {
            invalid.Add(field);
            return false;
        }
    }
}
