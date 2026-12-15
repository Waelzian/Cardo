using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class PluginMetadataService
{
    private async Task<PluginMetadataItemResponse> FindItemAsync(
        Guid deploymentId,
        string plugin,
        CancellationToken cancellationToken)
    {
        var row = await db.GatewayPluginMetadata
            .FirstAsync(
                x => x.DeploymentId == deploymentId && x.PluginName == plugin,
                cancellationToken);
        var policy = await pluginPolicies.GetAsync(deploymentId, cancellationToken);
        var schema = policy.MetadataSchemas.GetValueOrDefault(plugin) ?? [];

        return new PluginMetadataItemResponse(
            plugin,
            PluginCatalog.Find(plugin)?.DisplayName ?? plugin,
            schema.ToJsonString(),
            PluginSchemaStore.ParseSchema(row.Body),
            row.UpdatedAt,
            RowVersion.Read(db, row));
    }

    /// <summary>
    /// cors 元数据的 allow_origins 键会被路由/全局/分组插件的
    /// allow_origins_by_metadata 引用；删除前必须阻断。
    /// </summary>
    private async Task<IReadOnlyList<string>> FindCorsReferencesAsync(
        Guid deploymentId,
        string metadataBody,
        CancellationToken cancellationToken)
    {
        if (PluginSchemaStore.ParseSchema(metadataBody)["allow_origins"] is not JsonObject origins
            || origins.Count == 0)
        {
            return [];
        }

        var keys = origins.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        var references = new List<string>();

        var routes = await db.GatewayRoutes
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId)
            .Select(x => new { x.Name, x.Plugins })
            .ToListAsync(cancellationToken);

        references.AddRange(routes
            .Where(x => ReferencesCors(x.Plugins, keys))
            .Select(x => $"路由 {x.Name}"));

        var global = await db.GatewayGlobalPlugins
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId)
            .Select(x => x.Plugins)
            .FirstOrDefaultAsync(cancellationToken);

        if (global is not null && ReferencesCors(global, keys))
        {
            references.Add("全局插件");
        }

        var groups = await db.GatewayConsumerGroups
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId)
            .Select(x => new { x.Name, x.Plugins })
            .ToListAsync(cancellationToken);

        references.AddRange(groups
            .Where(x => ReferencesCors(x.Plugins, keys))
            .Select(x => $"调用方分组 {x.Name}"));

        return references.Distinct(StringComparer.Ordinal).Take(20).ToList();
    }

    private static bool ReferencesCors(string pluginsJson, IReadOnlySet<string> keys)
    {
        if (RouteModelJson.ParsePlugins(pluginsJson)["cors"] is not JsonObject cors
            || cors["allow_origins_by_metadata"] is not JsonArray values)
        {
            return false;
        }

        return values
            .Select(x => x?.GetValue<string>())
            .Any(x => x is not null && keys.Contains(x));
    }

    /// <summary>认证插件由 Cardo 身份链路覆盖，拒绝清单与系统生成插件不开放元数据。</summary>
    private static bool IsConfigurable(string plugin)
        => PluginSupport.IsMetadataConfigurable(plugin);

    private static void RejectMeta(string plugin, JsonNode? node)
    {
        if (node is JsonObject obj)
        {
            foreach (var pair in obj)
            {
                if (string.Equals(pair.Key, "_meta", StringComparison.Ordinal))
                {
                    throw BusinessErrorException.InvalidField(
                        "invalid_plugin_metadata",
                        $"{plugin}._meta",
                        "元数据不能包含 _meta。");
                }

                RejectMeta(plugin, pair.Value);
            }
        }
        else if (node is JsonArray array)
        {
            foreach (var item in array)
            {
                RejectMeta(plugin, item);
            }
        }
    }
}
