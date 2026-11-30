using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 按部署合并插件目录：类型化定义、探测 schema、插件包与部署覆盖。
/// 编译、保存、密钥与目录接口共用同一份策略，避免“目录允许但发布拒绝”的漂移。
/// </summary>
public sealed partial class PluginPolicyService(CardoDbContext db)
{
    public async Task<PluginSchemaSet> GetSchemaSetAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var policy = await GetAsync(deploymentId, cancellationToken);
        return new PluginSchemaSet(policy.HttpSchemas, policy.StreamSchemas);
    }

    public async Task<PluginPolicySnapshot> GetAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
                             .AsNoTracking()
                             .FirstOrDefaultAsync(
                                 x => x.Id == deploymentId && x.DeletedAt == null,
                                 cancellationToken)
                         ?? throw BusinessErrorException.NotFound("网关部署");

        var entries = await db.GatewayPluginCatalogEntries
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var packRows = await db.GatewayPluginPacks
            .AsNoTracking()
            .Where(x => x.Status == PluginPackStatuses.Active
                        && x.DeletedAt == null
                        && x.CurrentVersionId != null)
            .Include(x => x.CurrentVersion)
            .ToListAsync(cancellationToken);

        var packs = packRows
            .Where(x => x.CurrentVersion is not null)
            .Select(x => PluginPackManifest.ToDefinition(x, x.CurrentVersion!))
            .ToList();

        var overrides = await db.GatewayPluginOverrides
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        return Build(deployment.IdentityMode, deployment.UnsafePluginsEnabled, entries, packs, overrides);
    }

    public static PluginPolicySnapshot Build(
        string identityMode,
        bool unsafePluginsEnabled,
        IReadOnlyList<GatewayPluginCatalogEntry> entries,
        IReadOnlyList<PluginPackDefinition> packs,
        IReadOnlyList<GatewayPluginOverride> overrides)
    {
        var typed = PluginCatalog.Plugins.ToDictionary(x => x.Name, StringComparer.Ordinal);
        var httpEntries = entries
            .Where(x => !x.Name.StartsWith(PluginSchemaStore.StreamPrefix, StringComparison.Ordinal))
            .ToDictionary(x => x.Name, StringComparer.Ordinal);
        var streamEntries = entries
            .Where(x => x.Name.StartsWith(PluginSchemaStore.StreamPrefix, StringComparison.Ordinal))
            .ToDictionary(x => x.Name[PluginSchemaStore.StreamPrefix.Length..], StringComparer.Ordinal);
        var packByName = packs.ToDictionary(x => x.Name, StringComparer.Ordinal);
        var overrideByName = overrides.ToDictionary(x => x.PluginName, StringComparer.Ordinal);
        var probed = entries.Count > 0;

        var plugins = new Dictionary<string, EffectivePlugin>(StringComparer.Ordinal);
        var httpSchemas = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        var streamSchemas = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        var metadataSchemas = new Dictionary<string, JsonObject>(StringComparer.Ordinal);

        foreach (var definition in typed.Values)
        {
            httpEntries.TryGetValue(definition.Name, out var detected);
            packByName.TryGetValue(definition.Name, out var pack);
            overrideByName.TryGetValue(definition.Name, out var over);
            BuildHttpEntry(
                definition,
                detected,
                pack,
                over,
                probed,
                identityMode,
                unsafePluginsEnabled,
                plugins,
                httpSchemas,
                metadataSchemas);
        }

        foreach (var entry in httpEntries.Values)
        {
            if (typed.ContainsKey(entry.Name) || IsSystemOnly(entry.Name, identityMode))
            {
                continue;
            }

            packByName.TryGetValue(entry.Name, out var pack);
            overrideByName.TryGetValue(entry.Name, out var over);
            BuildHttpEntry(
                null,
                entry,
                pack,
                over,
                probed,
                identityMode,
                unsafePluginsEnabled,
                plugins,
                httpSchemas,
                metadataSchemas);
        }

        foreach (var entry in streamEntries.Values)
        {
            var name = entry.Name.StartsWith(PluginSchemaStore.StreamPrefix, StringComparison.Ordinal)
                ? entry.Name[PluginSchemaStore.StreamPrefix.Length..]
                : entry.Name;

            if (IsSystemOnly(name, identityMode)
                || PluginSupport.IsRejected(name, unsafePluginsEnabled)
                || PluginSupport.IsIdentityCovered(name)
                || AuthPluginPolicy.GeneratedBy(name) is not null)
            {
                continue;
            }

            packByName.TryGetValue(name, out var pack);
            overrideByName.TryGetValue(name, out var over);
            var detectedSchema = PluginSchemaStore.ParseSchema(entry.Schema);
            var metadata = entry.MetadataSchema is null
                ? null
                : PluginSchemaStore.ParseSchema(entry.MetadataSchema);
            var warning = WarningFor(name, identityMode, unsafePluginsEnabled, pack, isStream: true);
            var encryptFields = PluginSupport.EncryptFields(
                name,
                detectedSchema,
                Concat(pack?.EncryptFields, over?.EncryptFields));
            var schema = MergeSchema(detectedSchema, encryptFields)!;

            plugins[PluginPositions.Stream + ":" + name] = new EffectivePlugin(
                name,
                PluginCatalog.Find(name),
                schema,
                metadata ?? Parse(pack?.MetadataSchema),
                SanitizePositions(name, [PluginPositions.Stream], over),
                encryptFields,
                over?.Enabled ?? true,
                over?.Trusted ?? false,
                true,
                SourceOf(pack, over),
                warning,
                PluginSupport.IsIdentityCovered(name) ? RouteAuthPlanes.Native : null,
                AuthPluginPolicy.GeneratedBy(name),
                AuthPluginPolicy.CredentialTypeFor(name));

            streamSchemas[name] = schema;

            if (metadata is not null)
            {
                metadataSchemas[name] = metadata;
            }
        }

        // 插件包中尚未探测到的插件：允许离线配置，但目录标记为未装载。
        foreach (var pack in packs)
        {
            if (plugins.ContainsKey(pack.Name) || typed.ContainsKey(pack.Name) || streamEntries.ContainsKey(pack.Name))
            {
                continue;
            }

            overrideByName.TryGetValue(pack.Name, out var over);
            var rawSchema = Parse(pack.Schema) ?? new JsonObject { ["type"] = "object" };
            var metadata = Parse(pack.MetadataSchema);
            var positions = SanitizePositions(
                pack.Name,
                pack.Positions.Count > 0 ? pack.Positions : [PluginPositions.Route],
                over);
            var httpPositions = positions.Where(x => x != PluginPositions.Stream).ToList();
            var encryptFields = PluginSupport.EncryptFields(
                pack.Name,
                rawSchema,
                Concat(pack.EncryptFields, over?.EncryptFields));
            var schema = MergeSchema(rawSchema, encryptFields)!;

            if (httpPositions.Count > 0)
            {
                plugins[pack.Name] = new EffectivePlugin(
                    pack.Name,
                    null,
                    schema,
                    metadata,
                    httpPositions,
                    encryptFields,
                    over?.Enabled ?? true,
                    over?.Trusted ?? false,
                    false,
                    SourceOf(pack, over),
                    WarningFor(pack.Name, identityMode, unsafePluginsEnabled, pack, isStream: false),
                    PluginSupport.IsIdentityCovered(pack.Name) ? RouteAuthPlanes.Native : null,
                    AuthPluginPolicy.GeneratedBy(pack.Name),
                    AuthPluginPolicy.CredentialTypeFor(pack.Name));

                httpSchemas[pack.Name] = schema;
            }

            if (positions.Contains(PluginPositions.Stream))
            {
                plugins[PluginPositions.Stream + ":" + pack.Name] = new EffectivePlugin(
                    pack.Name,
                    null,
                    schema,
                    metadata,
                    [PluginPositions.Stream],
                    encryptFields,
                    over?.Enabled ?? true,
                    over?.Trusted ?? false,
                    false,
                    SourceOf(pack, over),
                    WarningFor(pack.Name, identityMode, unsafePluginsEnabled, pack, isStream: true),
                    PluginSupport.IsIdentityCovered(pack.Name) ? RouteAuthPlanes.Native : null,
                    AuthPluginPolicy.GeneratedBy(pack.Name),
                    AuthPluginPolicy.CredentialTypeFor(pack.Name));

                streamSchemas[pack.Name] = schema;
            }

            if (metadata is not null)
            {
                metadataSchemas[pack.Name] = metadata;
            }
        }

        // 覆盖可以只针对探测到的插件；不能凭空创造插件。
        foreach (var over in overrides.Where(x => !plugins.ContainsKey(x.PluginName)
                                                  && !plugins.ContainsKey(PluginPositions.Stream + ":" + x.PluginName)))
        {
            // 覆盖未知插件：保留为 route 位置，便于 schema 由后续插件包补全。
            var rawSchema = Parse(packByName.GetValueOrDefault(over.PluginName)?.Schema);
            var encryptFields = Concat(over.EncryptFields);
            var schema = MergeSchema(rawSchema, encryptFields);
            plugins[over.PluginName] = new EffectivePlugin(
                over.PluginName,
                null,
                schema,
                null,
                SanitizePositions(over.PluginName, [PluginPositions.Route], over),
                encryptFields,
                over.Enabled,
                over.Trusted,
                false,
                PluginSources.Override,
                WarningFor(over.PluginName, identityMode, unsafePluginsEnabled, null, isStream: false),
                PluginSupport.IsIdentityCovered(over.PluginName) ? RouteAuthPlanes.Native : null,
                AuthPluginPolicy.GeneratedBy(over.PluginName),
                AuthPluginPolicy.CredentialTypeFor(over.PluginName));

            if (schema is not null)
            {
                httpSchemas[over.PluginName] = schema;
            }
        }

        // 元数据只对可配置插件开放；克隆带入的旧行在发布期也会再校验。
        foreach (var name in metadataSchemas.Keys
                     .Where(x => !Compilation.PluginSupport.IsMetadataConfigurable(x))
                     .ToList())
        {
            metadataSchemas.Remove(name);
        }

        return new PluginPolicySnapshot(
            identityMode,
            unsafePluginsEnabled,
            plugins,
            httpSchemas,
            streamSchemas,
            metadataSchemas);
    }
}
