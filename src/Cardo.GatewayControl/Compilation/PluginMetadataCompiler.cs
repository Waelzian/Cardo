using System.Text.Json.Nodes;
using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 把部署级插件元数据编译为快照资源。元数据是实例级对象：
/// 每个插件一份，不含密钥，应用顺序在证书/上游之前。
/// </summary>
public static class PluginMetadataCompiler
{
    public static void Build(CompileContext context)
    {
        foreach (var row in context.Input.PluginMetadata)
        {
            var plugin = row.PluginName;

            if (!PluginSupport.IsMetadataConfigurable(plugin))
            {
                context.Block(
                    "plugin_metadata_not_configurable",
                    $"插件 {plugin} 不开放元数据配置；请删除该元数据。",
                    SnapshotResourceKinds.PluginMetadata,
                    plugin);
                continue;
            }

            if (!context.Input.PluginSchemas.ContainsKey(plugin))
            {
                context.Block(
                    "plugin_metadata_not_loaded",
                    $"插件 {plugin} 当前未装载，无法发布其元数据；请重新探测插件目录或删除该元数据。",
                    SnapshotResourceKinds.PluginMetadata,
                    plugin);
                continue;
            }

            if (!context.Input.MetadataSchemas.TryGetValue(plugin, out var schema))
            {
                context.Block(
                    "plugin_metadata_schema_missing",
                    $"插件 {plugin} 没有元数据 schema，无法发布；请重新探测插件目录。",
                    SnapshotResourceKinds.PluginMetadata,
                    plugin);
                continue;
            }

            if (ParseBody(row.Body) is not { } body)
            {
                context.Block(
                    "plugin_metadata_invalid",
                    $"插件 {plugin} 的元数据不是合法 JSON 对象。",
                    SnapshotResourceKinds.PluginMetadata,
                    plugin);
                continue;
            }

            try
            {
                JsonSchemaLite.Validate(plugin, body, schema);
            }
            catch (Shared.Abstractions.BusinessErrorException ex)
            {
                context.Block(
                    "plugin_metadata_invalid",
                    $"插件 {plugin} 的元数据无效：{ex.Message}",
                    SnapshotResourceKinds.PluginMetadata,
                    plugin);
                continue;
            }

            context.Add(
                SnapshotResourceKinds.PluginMetadata,
                plugin,
                body,
                [],
                []);
        }
    }

    private static JsonObject? ParseBody(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
