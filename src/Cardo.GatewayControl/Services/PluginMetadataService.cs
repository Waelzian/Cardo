using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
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
    PluginSchemaStore pluginSchemas,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PluginMetadataListResponse> ListAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        var schemas = await pluginSchemas.GetMetadataSchemasAsync(deploymentId, cancellationToken);

        var rows = await db.GatewayPluginMetadata
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);
        var byName = rows.ToDictionary(x => x.PluginName, StringComparer.Ordinal);

        var items = schemas
            .Where(x => IsConfigurable(x.Key))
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

        var schemas = await pluginSchemas.GetMetadataSchemasAsync(deploymentId, cancellationToken);
        if (!schemas.TryGetValue(plugin, out var schema))
        {
            throw BusinessErrorException.NotFound($"插件 {plugin} 的元数据");
        }

        if (!IsConfigurable(plugin))
        {
            throw BusinessErrorException.Invalid(
                "plugin_metadata_unavailable",
                $"插件 {plugin} 不开放元数据配置。");
        }

        if (request.Values is not JsonObject values)
        {
            throw BusinessErrorException.Invalid(
                "plugin_metadata_invalid",
                "元数据必须是 JSON 对象。");
        }

        RejectMeta(plugin, values);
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

        db.GatewayPluginMetadata.Remove(row);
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
        var schemas = await pluginSchemas.GetMetadataSchemasAsync(deploymentId, cancellationToken);
        var schema = schemas.GetValueOrDefault(plugin) ?? [];

        return new PluginMetadataItemResponse(
            plugin,
            PluginCatalog.Find(plugin)?.DisplayName ?? plugin,
            schema.ToJsonString(),
            PluginSchemaStore.ParseSchema(row.Body),
            row.UpdatedAt,
            RowVersion.Read(db, row));
    }

    /// <summary>认证插件由 Cardo 身份链路覆盖，拒绝清单与系统生成插件不开放元数据。</summary>
    private static bool IsConfigurable(string plugin)
        => !PluginSupport.Rejected.Contains(plugin, StringComparer.Ordinal)
           && !PluginSupport.IdentityCovered.Any(x => string.Equals(x.Name, plugin, StringComparison.Ordinal))
           && !PluginSupport.IsSystemGenerated(plugin);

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
