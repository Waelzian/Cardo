using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class PluginPolicyService
{
    private static void BuildHttpEntry(
        PluginDefinition? definition,
        GatewayPluginCatalogEntry? detected,
        PluginPackDefinition? pack,
        GatewayPluginOverride? over,
        bool probed,
        string identityMode,
        bool unsafePluginsEnabled,
        Dictionary<string, EffectivePlugin> plugins,
        Dictionary<string, JsonObject> schemas,
        Dictionary<string, JsonObject> metadataSchemas)
    {
        var name = definition?.Name ?? detected?.Name ?? string.Empty;

        if (name.Length == 0 || IsSystemOnly(name, identityMode))
        {
            return;
        }

        if (PluginSupport.IsRejected(name)
            || PluginSupport.IsUnsafe(name) && !unsafePluginsEnabled)
        {
            return;
        }

        if (PluginSupport.IsIdentityCovered(name)
            && identityMode == GatewayIdentityModes.Cardo)
        {
            return;
        }

        var detectedSchema = detected is null ? null : PluginSchemaStore.ParseSchema(detected.Schema);
        var packSchema = Parse(pack?.Schema);
        var rawSchema = detectedSchema ?? (definition is null ? packSchema : null);
        var extraFields = Concat(pack?.EncryptFields, over?.EncryptFields);
        var encryptFields = PluginSupport.EncryptFields(name, detectedSchema, extraFields);
        var schema = MergeSchema(rawSchema, encryptFields);
        var metadata = detected?.MetadataSchema is { } metadataJson
            ? PluginSchemaStore.ParseSchema(metadataJson)
            : Parse(pack?.MetadataSchema);
        var positions = definition?.Positions
                        ?? (pack is { Positions.Count: > 0 }
                            ? pack.Positions
                            : [PluginPositions.Route, PluginPositions.Global, PluginPositions.ConsumerGroup]);

        positions = SanitizePositions(name, positions, over);

        if (pluginExists(plugins, name))
        {
            return;
        }

        plugins[name] = new EffectivePlugin(
            name,
            definition,
            schema,
            metadata,
            positions,
            encryptFields,
            over?.Enabled ?? true,
            over?.Trusted ?? false,
            detected is not null || !probed && definition is not null,
            SourceOf(pack, over, definition),
            WarningFor(name, identityMode, unsafePluginsEnabled, pack, isStream: false),
            PluginSupport.IsIdentityCovered(name) ? RouteAuthPlanes.Native : null,
            AuthPluginPolicy.GeneratedBy(name),
            AuthPluginPolicy.CredentialTypeFor(name));

        if (schema is not null)
        {
            schemas[name] = schema;
        }

        if (metadata is not null)
        {
            metadataSchemas[name] = metadata;
        }

        static bool pluginExists(Dictionary<string, EffectivePlugin> map, string name)
            => map.ContainsKey(name);
    }

    private static IReadOnlyList<string> SanitizePositions(
        string name,
        IReadOnlyList<string> positions,
        GatewayPluginOverride? over)
    {
        var result = (over?.Positions is { Count: > 0 } ? over.Positions : positions)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (name == "cors")
        {
            result.Remove(PluginPositions.Global);
        }

        if (PluginSupport.IsSystemGenerated(name))
        {
            result.Remove(PluginPositions.Global);
            result.Remove(PluginPositions.ConsumerGroup);
        }

        // 认证插件只在路由位置生效：不能挂全局/消费者组/stream，避免绕过 Cardo 或误配。
        if (PluginSupport.IsIdentityCovered(name) || AuthPluginPolicy.GeneratedBy(name) is not null)
        {
            result.Remove(PluginPositions.Global);
            result.Remove(PluginPositions.ConsumerGroup);
            result.Remove(PluginPositions.Stream);

            if (!result.Contains(PluginPositions.Route, StringComparer.Ordinal))
            {
                result.Add(PluginPositions.Route);
            }
        }

        return result;
    }

    private static string? WarningFor(
        string name,
        string identityMode,
        bool unsafePluginsEnabled,
        PluginPackDefinition? pack,
        bool isStream)
    {
        if (PluginSupport.IsUnsafe(name) && unsafePluginsEnabled)
        {
            return "允许在数据面执行代码，风险由部署方承担。";
        }

        if (PluginSupport.IsIdentityCovered(name) && !GatewayIdentityModes.UsesCardo(identityMode))
        {
            return "该插件绕过 Cardo 会话、同意、Scope、撤销与审计；认证决策只记录在 APISIX。";
        }

        return null;
    }

    private static string SourceOf(
        PluginPackDefinition? pack,
        GatewayPluginOverride? over,
        PluginDefinition? definition = null)
    {
        if (over is not null)
        {
            return PluginSources.Override;
        }

        if (pack is not null)
        {
            return PluginSources.Pack;
        }

        return definition is not null ? PluginSources.Typed : PluginSources.Detected;
    }

    private static JsonObject? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(json) as JsonObject;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// 把有效加密字段写入 schema 副本，供观测/漂移/发布步骤复用现有 sanitizer；
    /// 额外关键字对 APISIX schema 校验无影响。
    /// </summary>
    private static JsonObject? MergeSchema(JsonObject? schema, IReadOnlyList<string> encryptFields)
    {
        if (schema is null && encryptFields.Count == 0)
        {
            return null;
        }

        var clone = schema is null
            ? new JsonObject { ["type"] = "object" }
            : (JsonObject)schema.DeepClone();

        var existing = (clone["encrypt_fields"] as JsonArray)?
            .Select(x => x?.GetValue<string>())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x!)
            .ToList() ?? [];

        var merged = existing
            .Concat(encryptFields)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (merged.Count > 0)
        {
            clone["encrypt_fields"] = new JsonArray(merged.Select(x => (JsonNode?)x).ToArray());
        }

        return clone;
    }

    private static IReadOnlyList<string> Concat(params IEnumerable<string>?[] values)
        => values
            .Where(x => x is not null)
            .SelectMany(x => x!)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private static bool IsSystemOnly(string name, string identityMode)
        => name == "traffic-split"
           || (PluginSupport.IsSystemGenerated(name)
               && name != "proxy-rewrite"
               && !GatewayIdentityModes.AllowsNative(identityMode));
}
