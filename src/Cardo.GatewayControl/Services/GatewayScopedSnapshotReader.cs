using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Security;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 读取历史已发布快照中的环境切片、密钥与策略基线，供分区编译与回滚合并使用。
/// </summary>
internal static class GatewayScopedSnapshotReader
{
    public static List<CompiledResource> SelectResources(
        IEnumerable<SnapshotResource> resources,
        Dictionary<(string Kind, string ResourceId), List<CompiledSecret>> secretMap,
        bool keepTargetEnv,
        Guid targetEnvironmentId,
        bool keepGlobal)
    {
        var result = new List<CompiledResource>();
        var target = targetEnvironmentId.ToString();

        foreach (var row in resources)
        {
            var body = JsonNode.Parse(row.Body) as JsonObject ?? [];
            var envId = ReadEnvironmentId(body);
            var isGlobal = row.Kind is SnapshotResourceKinds.GlobalRule or SnapshotResourceKinds.PluginMetadata
                           || ReadOwner(body) == GatewayLabels.OwnerNativeValue;
            var effectiveEnvId = envId ?? WorkspaceDefaults.DefaultEnvironmentId.ToString();

            var include = isGlobal
                ? keepGlobal
                : keepTargetEnv
                    ? string.Equals(effectiveEnvId, target, StringComparison.OrdinalIgnoreCase)
                    : !string.Equals(effectiveEnvId, target, StringComparison.OrdinalIgnoreCase);

            if (!include)
            {
                continue;
            }

            var deps = ParseDependencies(row.Dependencies);
            var secrets = secretMap.GetValueOrDefault((row.Kind, row.ResourceId)) ?? [];
            result.Add(new CompiledResource(row.Kind, row.ResourceId, body, row.Hash, secrets, deps));
        }

        return result;
    }

    public static async Task<Dictionary<(string Kind, string ResourceId), List<CompiledSecret>>> LoadSecretsAsync(
        CardoDbContext db,
        GatewaySecretProtector protector,
        Guid snapshotId,
        CancellationToken ct)
    {
        var rows = await db.SnapshotSecrets
            .AsNoTracking()
            .Where(x => x.SnapshotId == snapshotId)
            .ToListAsync(ct);

        var result = new Dictionary<(string Kind, string ResourceId), List<CompiledSecret>>();
        foreach (var row in rows)
        {
            try
            {
                var value = protector.UnprotectPluginSecret(row.Ciphertext);
                var key = (row.Kind, row.ResourceId);
                if (!result.TryGetValue(key, out var list))
                {
                    list = [];
                    result[key] = list;
                }

                list.Add(new CompiledSecret(row.Kind, row.ResourceId, row.FieldPath, value));
            }
            catch (CryptographicException)
            {
                throw BusinessErrorException.Conflict("snapshot_secret_unreadable", "已有快照密钥无法解密。");
            }
        }

        return result;
    }

    public static List<CompiledRoutePolicy> MergePolicies(
        string? appliedPoliciesJson,
        IReadOnlyList<CompiledRoutePolicy> currentPolicies,
        IReadOnlyList<CompiledResource> preservedResources)
    {
        var preservedIds = preservedResources
            .Where(x => x.Kind == SnapshotResourceKinds.Route)
            .Select(x => x.ResourceId)
            .ToHashSet(StringComparer.Ordinal);

        return ParsePolicies(appliedPoliciesJson)
            .Where(x => preservedIds.Contains(x.RouteId))
            .Concat(currentPolicies)
            .OrderBy(x => x.RouteId, StringComparer.Ordinal)
            .ToList();
    }

    public static List<CompiledRoutePolicy> ParsePolicies(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<CompiledRoutePolicy>>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string? ReadEnvironmentId(JsonObject body)
        => body["labels"] is JsonObject labels && labels[GatewayLabels.Environment] is { } node
            ? node.GetValue<string>()
            : null;

    private static string? ReadOwner(JsonObject body)
        => body["labels"] is JsonObject labels && labels[GatewayLabels.Owner] is { } node
            ? node.GetValue<string>()
            : null;

    private static IReadOnlyList<ResourceDependency> ParseDependencies(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<ResourceDependency>>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
