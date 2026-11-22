using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 变更集是派生视图：当前草稿的管理状态 vs 该部署最近一次 converged 发布的 baseline。
/// 发布时会把当时的编译结果与 diff 冻结进发布记录。
/// </summary>
public sealed class ChangesetService(
    CardoDbContext db,
    GatewayCompilationService compilation)
{
    public async Task<ChangesetResponse> GetAsync(Guid deploymentId, CancellationToken cancellationToken)
    {
        var compiled = await compilation.CompileAsync(deploymentId, cancellationToken);

        var baseRelease = await db.GatewayReleases
            .Where(x => x.DeploymentId == deploymentId && x.Status == ReleaseStatuses.Converged)
            .OrderByDescending(x => x.CompletedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var baseBaseline = "{}";
        Guid? baseReleaseId = null;
        long? baseVersion = null;

        if (baseRelease is not null)
        {
            baseReleaseId = baseRelease.Id;
            baseVersion = baseRelease.Version;

            var snapshot = await db.ConfigSnapshots
                .Where(x => x.Id == baseRelease.SnapshotId)
                .Select(x => x.Baseline)
                .FirstOrDefaultAsync(cancellationToken);

            if (snapshot is not null)
            {
                baseBaseline = snapshot;
            }
        }

        var items = Diff(baseBaseline, compiled.Baseline);

        return new ChangesetResponse(
            deploymentId,
            baseReleaseId,
            baseVersion,
            items.Count,
            compiled.Upstreams.Count,
            compiled.Routes.Count,
            compiled.Policies.Count,
            items,
            compiled.Blocking
                .Select(x => new CompileIssueResponse(x.Code, x.Message, x.Kind, x.ResourceId, x.ResourceName))
                .ToList(),
            compiled.Warnings);
    }

    public async Task<IReadOnlyList<ChangesetItem>> FreezeAsync(
        Guid deploymentId,
        string baseline,
        CancellationToken cancellationToken)
    {
        var baseRelease = await db.GatewayReleases
            .Where(x => x.DeploymentId == deploymentId && x.Status == ReleaseStatuses.Converged)
            .OrderByDescending(x => x.CompletedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (baseRelease?.SnapshotId is not { } snapshotId)
        {
            return Diff("{}", baseline);
        }

        var baseBaseline = await db.ConfigSnapshots
            .Where(x => x.Id == snapshotId)
            .Select(x => x.Baseline)
            .FirstOrDefaultAsync(cancellationToken);

        return Diff(baseBaseline ?? "{}", baseline);
    }

    private static List<ChangesetItem> Diff(string beforeJson, string afterJson)
    {
        var before = Parse(beforeJson);
        var after = Parse(afterJson);

        var items = new List<ChangesetItem>();

        foreach (var (kind, property, nameProperty) in Collections)
        {
            var left = Map(before, property);
            var right = Map(after, property);

            foreach (var pair in right)
            {
                var name = ReadName(pair.Value, nameProperty);

                if (!left.TryGetValue(pair.Key, out var previous))
                {
                    items.Add(new ChangesetItem(kind, pair.Key, name, "added"));
                }
                else if (!JsonNode.DeepEquals(previous, pair.Value))
                {
                    items.Add(new ChangesetItem(kind, pair.Key, name, "modified"));
                }
            }

            foreach (var pair in left.Where(x => !right.ContainsKey(x.Key)))
            {
                items.Add(new ChangesetItem(kind, pair.Key, ReadName(pair.Value, nameProperty), "removed"));
            }
        }

        return items
            .OrderBy(x => KindOrder(x.Kind))
            .ThenBy(x => x.Name, StringComparer.Ordinal)
            .ToList();
    }

    private static readonly (string Kind, string Property, string NameProperty)[] Collections =
    [
        ("application", "applications", "name"),
        ("certificate", "certificates", "name"),
        ("consumerGroup", "consumerGroups", "name"),
        ("consumer", "consumers", "username"),
        ("credential", "credentials", "keyPrefix"),
        ("upstream", "clusters", "name"),
        ("destination", "destinations", "host"),
        ("route", "routes", "name"),
        ("routeBinding", "bindings", "id"),
        ("globalPlugin", "globalPlugins", "name"),
    ];

    private static int KindOrder(string kind) => kind switch
    {
        "application" => 0,
        "certificate" => 1,
        "consumerGroup" => 2,
        "consumer" => 3,
        "credential" => 4,
        "upstream" => 5,
        "destination" => 6,
        "route" => 7,
        "routeBinding" => 8,
        "globalPlugin" => 9,
        _ => 10,
    };

    private static JsonObject Parse(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject ?? [];
        }
        catch (System.Text.Json.JsonException)
        {
            return [];
        }
    }

    private static Dictionary<string, JsonNode?> Map(JsonObject root, string property)
    {
        var result = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);

        if (root[property] is not JsonArray array)
        {
            return result;
        }

        foreach (var item in array.OfType<JsonObject>())
        {
            var id = item["id"]?.GetValue<string>();
            if (id is not null)
            {
                result[id] = item;
            }
        }

        return result;
    }

    private static string ReadName(JsonNode? node, string property)
    {
        if (node is not JsonObject obj)
        {
            return string.Empty;
        }

        if (property == "host")
        {
            var host = obj["host"]?.GetValue<string>() ?? string.Empty;
            var port = obj["port"]?.GetValue<int>() ?? 0;
            return $"{host}:{port}";
        }

        return obj[property]?.GetValue<string>() ?? string.Empty;
    }
}
