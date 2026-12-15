using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class CloneService
{
    private async Task<int> CopyGlobalPluginsAsync(
        Guid sourceId,
        Guid targetId,
        Actor actor,
        DateTimeOffset now,
        IReadOnlyDictionary<string, System.Text.Json.Nodes.JsonObject> schemas,
        CancellationToken cancellationToken)
    {
        var global = await db.GatewayGlobalPlugins
            .FirstOrDefaultAsync(x => x.DeploymentId == sourceId, cancellationToken);

        if (global is null)
        {
            return 0;
        }

        db.GatewayGlobalPlugins.Add(new GatewayGlobalPlugin
        {
            DeploymentId = targetId,
            Plugins = global.Plugins,
            CreatedAt = now,
            UpdatedAt = now,
            UpdatedBy = actor.Id,
        });

        await pluginSecrets.CopyAsync(
            sourceId,
            targetId,
            "global",
            sourceId.ToString(),
            targetId.ToString(),
            RouteModelJson.ParsePlugins(global.Plugins),
            schemas,
            cancellationToken);

        return 1;
    }

    private async Task<int> CopyPluginMetadataAsync(
        Guid sourceId,
        Guid targetId,
        Actor actor,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var rows = await db.GatewayPluginMetadata
            .AsNoTracking()
            .Where(x => x.DeploymentId == sourceId)
            .OrderBy(x => x.PluginName)
            .ToListAsync(cancellationToken);

        foreach (var row in rows)
        {
            db.GatewayPluginMetadata.Add(new GatewayPluginMetadata
            {
                Id = Guid.CreateVersion7(),
                DeploymentId = targetId,
                PluginName = row.PluginName,
                Body = row.Body,
                Hash = row.Hash,
                CreatedAt = now,
                CreatedBy = actor.Id,
                UpdatedAt = now,
                UpdatedBy = actor.Id,
            });
        }

        return rows.Count;
    }

    private async Task<int> CopyNativeResourcesAsync(
        Guid sourceId,
        Guid targetId,
        Actor actor,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var resources = await db.GatewayNativeResources
            .Include(x => x.Secrets)
            .Where(x => x.DeploymentId == sourceId)
            .OrderBy(x => x.Kind)
            .ThenBy(x => x.ResourceId)
            .ToListAsync(cancellationToken);

        foreach (var resource in resources)
        {
            var newId = Guid.CreateVersion7();

            var copy = new GatewayNativeResource
            {
                Id = newId,
                DeploymentId = targetId,
                Kind = resource.Kind,
                ResourceId = resource.ResourceId,
                Body = resource.Body,
                Hash = resource.Hash,
                Dependencies = resource.Dependencies,
                Enabled = resource.Enabled,
                CreatedAt = now,
                UpdatedAt = now,
                CreatedBy = actor.Id,
            };

            foreach (var secret in resource.Secrets)
            {
                copy.Secrets.Add(new GatewayNativeResourceSecret
                {
                    Id = Guid.CreateVersion7(),
                    NativeResourceId = newId,
                    FieldPath = secret.FieldPath,
                    Ciphertext = protector.ProtectPluginSecret(
                        protector.UnprotectPluginSecret(secret.Ciphertext)),
                    UpdatedAt = now,
                });
            }

            db.GatewayNativeResources.Add(copy);
        }

        return resources.Count;
    }

    private async Task<int> CopyResourcePatchesAsync(
        Guid sourceId,
        Guid targetId,
        Actor actor,
        DateTimeOffset now,
        IReadOnlyDictionary<string, string> idMap,
        CancellationToken cancellationToken)
    {
        var patches = await db.GatewayResourcePatches
            .Where(x => x.DeploymentId == sourceId)
            .ToListAsync(cancellationToken);

        foreach (var patch in patches)
        {
            var resourceId = idMap.GetValueOrDefault($"{patch.Kind}:{patch.ResourceId}") ?? patch.ResourceId;

            db.GatewayResourcePatches.Add(new GatewayResourcePatch
            {
                DeploymentId = targetId,
                Kind = patch.Kind,
                ResourceId = resourceId,
                Patch = patch.Patch,
                UpdatedBy = actor.Id,
                UpdatedAt = now,
            });
        }

        return patches.Count;
    }
}
