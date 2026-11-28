using System.Text.Json;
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

/// <summary>
/// 部署级插件元数据草稿：只允许已装载、面板目录允许且探测到 metadata_schema 的插件；
/// 保存只写草稿，发布时编译进快照。
/// </summary>
public sealed class PluginMetadataService(
    CardoDbContext db,
    DeploymentService deployments,
    PluginPolicyService pluginPolicies,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PluginMetadataListResponse> ListAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        var policy = await pluginPolicies.GetAsync(deploymentId, cancellationToken);
        var schemas = policy.MetadataSchemas;

        var rows = await db.GatewayPluginMetadata
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);
        var byName = rows.ToDictionary(x => x.PluginName, StringComparer.Ordinal);

        var items = schemas
            .Where(x => policy.Find(x.Key) is { Enabled: true })
            .OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x =>
            {
                byName.TryGetValue(x.Key, out var row);
                return new PluginMetadataItemResponse(
                    x.Key,
                    PluginCatalog.Find(x.Key)?.DisplayName ?? x.Key,
                    x.Value.ToJsonString(),
                    row is null ? null : PluginSchemaStore.ParseSchema(row.Body),
                    row?.UpdatedAt,
                    row is null ? null : RowVersion.Read(db, row));
            })
            .ToList();

        return new PluginMetadataListResponse(
            deployment.Id,
            deployment.PluginCatalogUpdatedAt,
            items);
    }

    public async Task<PluginMetadataItemResponse> SaveAsync(
        Guid deploymentId,
        string plugin,
        PluginMetadataUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var policy = await pluginPolicies.GetAsync(deploymentId, cancellationToken);

        if (!policy.MetadataSchemas.TryGetValue(plugin, out var schema)
            || policy.Find(plugin) is not { Enabled: true })
        {
            throw BusinessErrorException.NotFound($"插件 {plugin} 的元数据");
        }

        if (request.Values is not JsonObject values)
        {
            throw BusinessErrorException.Invalid(
                "plugin_metadata_invalid",
                "元数据必须是 JSON 对象。");
        }

        RejectMeta(plugin, values);

        // APISIX 管理的顶层字段不能由面板写入，否则会随 body 一起发布。
        foreach (var managed in new[] { "id", "create_time", "update_time" })
        {
            if (values.ContainsKey(managed))
            {
                throw BusinessErrorException.InvalidField(
                    "metadata_managed_field",
                    $"{plugin}.{managed}",
                    "该字段由 APISIX 管理，不能写入。");
            }
        }

        JsonSchemaLite.Validate(plugin, values, schema);

        var normalized = (JsonObject)ResourceNormalizer.Normalize(values);
        var hash = ResourceNormalizer.Hash(normalized);
        var now = clock.UtcNow;

        var row = await db.GatewayPluginMetadata
            .FirstOrDefaultAsync(
                x => x.DeploymentId == deploymentId && x.PluginName == plugin,
                cancellationToken);

        if (row is null)
        {
            row = new GatewayPluginMetadata
            {
                Id = Guid.CreateVersion7(),
                DeploymentId = deploymentId,
                PluginName = plugin,
                CreatedAt = now,
                CreatedBy = actor.Id,
            };
            db.GatewayPluginMetadata.Add(row);
        }
        else
        {
            RowVersion.Apply(db, row, request.Version);
        }

        row.Body = normalized.ToJsonString();
        row.Hash = hash;
        row.UpdatedAt = now;
        row.UpdatedBy = actor.Id;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw RowVersion.Conflict();
        }

        await audit.WriteAsync(
            "gateway.plugin_metadata.saved",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new { plugin, hash }),
            actor.IpAddress,
            cancellationToken);

        return await FindItemAsync(deploymentId, plugin, cancellationToken);
    }

    public async Task DeleteAsync(
        Guid deploymentId,
        string plugin,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var row = await db.GatewayPluginMetadata
            .FirstOrDefaultAsync(
                x => x.DeploymentId == deploymentId && x.PluginName == plugin,
                cancellationToken);

        if (row is null)
        {
            return;
        }

        var references = await FindCorsReferencesAsync(deploymentId, row.Body, cancellationToken);

        if (references.Count > 0)
        {
            throw BusinessErrorException.Conflict(
                "plugin_metadata_in_use",
                $"元数据 {plugin} 仍被引用：{string.Join('、', references)}；请先解除引用。");
        }

        db.GatewayPluginMetadata.Remove(row);
        await ResourcePatchCleanup.RemoveAsync(
            db,
            deploymentId,
            SnapshotResourceKinds.PluginMetadata,
            plugin,
            cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.plugin_metadata.deleted",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new { plugin }),
            actor.IpAddress,
            cancellationToken);
    }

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
