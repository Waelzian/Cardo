using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class DriftService
{
    public async Task PersistObservedAsync(
        Guid deploymentId,
        IReadOnlyDictionary<string, ObservedState> observed,
        CancellationToken cancellationToken)
    {
        var existing = await db.ObservedResources
            .Where(x => x.DeploymentId == deploymentId)
            .ToDictionaryAsync(x => ApisixObservedReader.Key(x.Kind, x.ResourceId), cancellationToken);

        var now = clock.UtcNow;

        foreach (var pair in observed)
        {
            if (existing.Remove(pair.Key, out var row))
            {
                row.Body = pair.Value.Body.ToJsonString();
                row.Hash = ResourceNormalizer.Hash(pair.Value.Body);
                row.ModifiedIndex = pair.Value.ModifiedIndex;
                row.ObservedAt = now;
                continue;
            }

            db.ObservedResources.Add(new ObservedResource
            {
                DeploymentId = deploymentId,
                Kind = pair.Value.Kind,
                ResourceId = pair.Value.ResourceId,
                Body = pair.Value.Body.ToJsonString(),
                Hash = ResourceNormalizer.Hash(pair.Value.Body),
                ModifiedIndex = pair.Value.ModifiedIndex,
                ObservedAt = now,
            });
        }

        db.ObservedResources.RemoveRange(existing.Values);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static Dictionary<string, (JsonNode Body, string Hash)> BuildExpected(
        IReadOnlyList<SnapshotResource> resources)
    {
        var result = new Dictionary<string, (JsonNode, string)>(StringComparer.Ordinal);

        foreach (var resource in resources)
        {
            try
            {
                var body = JsonNode.Parse(resource.Body);
                if (body is not null)
                {
                    result[ApisixObservedReader.Key(resource.Kind, resource.ResourceId)] =
                        (body, resource.Hash);
                }
            }
            catch (JsonException)
            {
                // 快照损坏由 reconcile 报告；漂移比较跳过该资源。
            }
        }

        return result;
    }

    /// <summary>
    /// 剔除已处置项：处置按观测哈希绑定；哈希变化或处置过期/撤销后重新报告。
    /// </summary>
    private async Task<List<JsonObject>> SuppressDisposedAsync(
        Guid deploymentId,
        List<JsonObject> items,
        CancellationToken cancellationToken)
    {
        if (items.Count == 0)
        {
            return items;
        }

        var now = clock.UtcNow;
        var active = await db.DriftDispositions
            .Where(x => x.DeploymentId == deploymentId
                        && x.RevokedAt == null
                        && (x.ExpiresAt == null || x.ExpiresAt > now))
            .Select(x => new { x.Kind, x.ResourceId, x.ItemType, x.ObservedHash })
            .ToListAsync(cancellationToken);

        if (active.Count == 0)
        {
            return items;
        }

        var keys = active
            .Select(x => $"{x.Kind}:{x.ResourceId}:{x.ItemType}:{x.ObservedHash}")
            .ToHashSet(StringComparer.Ordinal);

        return items
            .Where(item => !keys.Contains(
                $"{item["kind"]?.GetValue<string>()}:{item["resourceId"]?.GetValue<string>()}"
                + $":{item["type"]?.GetValue<string>()}:{EffectiveHash(item)}"))
            .ToList();
    }

    /// <summary>观测哈希优先；缺失资源没有观测值时用期望哈希，配置变化后处置自然失效。</summary>
    public static string EffectiveHash(JsonObject item)
        => item["observedHash"]?.GetValue<string>()
           ?? item["expectedHash"]?.GetValue<string>()
           ?? string.Empty;

    private static List<JsonObject> Compare(
        IReadOnlyDictionary<string, (JsonNode Body, string Hash)> expected,
        IReadOnlyDictionary<string, ObservedState> observed)
    {
        var items = new List<JsonObject>();

        foreach (var pair in expected)
        {
            var (kind, resourceId) = SplitKey(pair.Key);

            if (!observed.TryGetValue(pair.Key, out var current))
            {
                items.Add(Item(
                    kind,
                    resourceId,
                    current: null,
                    DriftItemTypes.Missing,
                    pair.Value.Hash,
                    ReadItemEnvironmentId(pair.Value.Body, kind, fallbackDefault: true)));
                continue;
            }

            if (!ApisixVerification.MatchesManaged(pair.Value.Body, current.Body))
            {
                items.Add(Item(
                    kind,
                    resourceId,
                    current,
                    DriftItemTypes.Modified,
                    pair.Value.Hash,
                    ReadItemEnvironmentId(pair.Value.Body, kind, fallbackDefault: true)));
            }
        }

        foreach (var pair in observed.Where(x => !expected.ContainsKey(x.Key)))
        {
            var kind = pair.Value.Kind;
            items.Add(new JsonObject
            {
                ["kind"] = kind,
                ["resourceId"] = pair.Value.ResourceId,
                ["type"] = DriftItemTypes.Orphan,
                ["expectedHash"] = null,
                ["observedHash"] = ResourceNormalizer.Hash(pair.Value.Body),
                ["modifiedIndex"] = pair.Value.ModifiedIndex,
                ["environmentId"] = ReadItemEnvironmentId(pair.Value.Body, kind, fallbackDefault: false),
            });
        }

        return items;
    }

    private static JsonObject Item(
        string kind,
        string resourceId,
        ObservedState? current,
        string type,
        string expectedHash,
        string? environmentId)
        => new()
        {
            ["kind"] = kind,
            ["resourceId"] = resourceId,
            ["type"] = type,
            ["expectedHash"] = expectedHash,
            ["observedHash"] = current is null ? null : ResourceNormalizer.Hash(current.Body),
            ["modifiedIndex"] = current?.ModifiedIndex,
            ["environmentId"] = environmentId,
        };

    private static string? ReadItemEnvironmentId(JsonNode? body, string kind, bool fallbackDefault)
    {
        if (body?["labels"] is JsonObject labels)
        {
            if (labels[GatewayLabels.Environment]?.GetValue<string>() is { Length: > 0 } envValue
                && Guid.TryParse(envValue, out var envId))
            {
                return envId.ToString();
            }

            if (string.Equals(
                    labels[GatewayLabels.Owner]?.GetValue<string>(),
                    GatewayLabels.OwnerNativeValue,
                    StringComparison.Ordinal))
            {
                return null;
            }
        }

        if (!fallbackDefault
            || kind is SnapshotResourceKinds.GlobalRule or SnapshotResourceKinds.PluginMetadata)
        {
            return null;
        }

        return Cardo.Shared.WorkspaceDefaults.DefaultEnvironmentId.ToString();
    }

    private static (string Kind, string ResourceId) SplitKey(string key)
    {
        var index = key.IndexOf(':');
        return index < 0
            ? (key, string.Empty)
            : (key[..index], key[(index + 1)..]);
    }

    private static string Summarize(IReadOnlyCollection<JsonObject> items)
    {
        var missing = items.Count(x => x["type"]?.GetValue<string>() == DriftItemTypes.Missing);
        var modified = items.Count(x => x["type"]?.GetValue<string>() == DriftItemTypes.Modified);
        var orphan = items.Count(x => x["type"]?.GetValue<string>() == DriftItemTypes.Orphan);
        return $"{items.Count} 项漂移：{modified} 修改、{missing} 缺失、{orphan} 孤儿。";
    }
}
