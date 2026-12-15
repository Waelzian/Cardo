using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Declarative;

public sealed partial class DeclarativeImportService
{
    private static void EvaluateManaged(
        string section,
        string snapshotKind,
        string id,
        JsonObject body,
        IReadOnlyDictionary<string, string> snapshotHashes,
        List<DeclarativeItemResult> items,
        string? precomputedHash = null)
    {
        var key = $"{snapshotKind}:{id}";
        var hash = precomputedHash ?? ComparableHash(body);

        if (snapshotHashes.TryGetValue(key, out var expected) && string.Equals(expected, hash, StringComparison.Ordinal))
        {
            items.Add(new DeclarativeItemResult(section, id, "unchanged", null));
            return;
        }

        items.Add(new DeclarativeItemResult(
            section,
            id,
            "conflict",
            snapshotHashes.ContainsKey(key) ? "managed_kind_conflict" : "managed_resource_absent"));
    }

    private static void EvaluateNative(
        string section,
        string nativeKind,
        string id,
        JsonObject body,
        string hash,
        IReadOnlyDictionary<string, GatewayNativeResource> natives,
        bool overwriteNative,
        List<DeclarativeItemResult> items,
        List<AdoptPlan> plans)
    {
        natives.TryGetValue($"{nativeKind}:{id}", out var existing);

        if (existing is null)
        {
            items.Add(new DeclarativeItemResult(section, id, "adopt", null));
            plans.Add(new AdoptPlan(section, nativeKind, id, body, [], null, "adopt"));
            return;
        }

        if (string.Equals(ComparableHash(ParseBody(existing.Body)), hash, StringComparison.Ordinal))
        {
            items.Add(new DeclarativeItemResult(section, id, "unchanged", null));
            return;
        }

        if (!overwriteNative)
        {
            items.Add(new DeclarativeItemResult(section, id, "conflict", "native_resource_exists"));
            return;
        }

        items.Add(new DeclarativeItemResult(section, id, "adopt", "overwrite_native"));
        plans.Add(new AdoptPlan(section, nativeKind, id, body, [], existing, "adopt"));
    }

    private static void ValidateReferences(
        AdoptPlan plan,
        ReferenceSets sets,
        List<DeclarativeItemResult> items)
    {
        foreach (var (field, set, label) in new[]
                 {
                     ("upstream_id", sets.Upstreams, "upstream"),
                     ("service_id", sets.Services, "service"),
                     ("plugin_config_id", sets.PluginConfigs, "plugin_config"),
                     ("consumer_group_id", sets.ConsumerGroups, "consumer_group"),
                 })
        {
            if (TryReadString(plan.Body[field], out var value) && value.Length > 0)
            {
                if (!set.Contains(value))
                {
                    SetItem(items, plan.Section, plan.ResourceId, "invalid", $"missing_reference:{label}:{value}");
                    return;
                }
            }
        }
    }

    private static void ApplySecrets(
        List<AdoptPlan> plans,
        IReadOnlyDictionary<string, IReadOnlyList<DeclarativeSecretInput>> secretInputs,
        List<DeclarativeItemResult> items)
    {
        foreach (var plan in plans.Where(x => x.Action == "adopt"))
        {
            var keys = new[]
            {
                $"{plan.NativeKind}:{plan.ResourceId}",
                $"{plan.Section}:{plan.ResourceId}",
            };
            var provided = keys
                .Where(secretInputs.ContainsKey)
                .SelectMany(key => secretInputs[key])
                .ToList();

            foreach (var secret in provided)
            {
                try
                {
                    SecretPaths.Set(plan.Body, secret.FieldPath, secret.Value);
                    plan.SecretFields.Add(secret.FieldPath);
                }
                catch (InvalidOperationException)
                {
                    // 路径与 body 不匹配时按缺失处理。
                }
            }

            var markers = new List<string>();
            CollectMarkers(plan.Body, string.Empty, markers);

            if (markers.Count > 0)
            {
                SetItem(items, plan.Section, plan.ResourceId, "invalid",
                    $"missing_secret:{string.Join(",", markers)}");
            }
        }
    }

    private static void CollectMarkers(JsonNode? node, string path, List<string> found)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var pair in obj)
                {
                    CollectMarkers(pair.Value, path.Length == 0 ? pair.Key : $"{path}.{pair.Key}", found);
                }

                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    CollectMarkers(array[i], $"{path}[{i}]", found);
                }

                break;
            case JsonValue value:
                if (value.TryGetValue<string>(out var text)
                    && text == DeclarativeFormat.SecretMarker)
                {
                    found.Add(path);
                }

                break;
        }
    }

    private static ReferenceSets BuildReferenceSets(
        JsonObject document,
        IEnumerable<string> snapshotKeys,
        IEnumerable<string> nativeKeys)
    {
        var upstreams = new HashSet<string>(StringComparer.Ordinal);
        var services = new HashSet<string>(StringComparer.Ordinal);
        var pluginConfigs = new HashSet<string>(StringComparer.Ordinal);
        var groups = new HashSet<string>(StringComparer.Ordinal);

        foreach (var section in DeclarativeFormat.Sections)
        {
            if (document[section] is not JsonArray array)
            {
                continue;
            }

            foreach (var node in array.OfType<JsonObject>())
            {
                var id = ReadId(section, node);

                if (id is null)
                {
                    continue;
                }

                switch (section)
                {
                    case "upstreams":
                        upstreams.Add(id);
                        break;
                    case "services":
                        services.Add(id);
                        break;
                    case "plugin_configs":
                        pluginConfigs.Add(id);
                        break;
                    case "consumer_groups":
                        groups.Add(id);
                        break;
                }
            }
        }

        foreach (var key in snapshotKeys.Concat(nativeKeys))
        {
            var parts = key.Split(':', 2);

            if (parts.Length != 2)
            {
                continue;
            }

            switch (parts[0])
            {
                case SnapshotResourceKinds.Upstream:
                    upstreams.Add(parts[1]);
                    break;
                case SnapshotResourceKinds.Service:
                    services.Add(parts[1]);
                    break;
                case SnapshotResourceKinds.PluginConfig:
                    pluginConfigs.Add(parts[1]);
                    break;
                case SnapshotResourceKinds.ConsumerGroup:
                    groups.Add(parts[1]);
                    break;
            }
        }

        return new ReferenceSets(upstreams, services, pluginConfigs, groups);
    }
}
