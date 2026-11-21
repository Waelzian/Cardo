using System.Text.Json.Nodes;
using Mc609.Data.Entities;
using Mc609.Gateway.Configuration;
using Mc609.Gateway.Models;

namespace Mc609.Gateway.Services;

/// <summary>载荷对象 ID 集合：判定一次变更是否影响运行面。</summary>
public sealed record GatewayPayloadIds(
    IReadOnlySet<Guid> RouteIds,
    IReadOnlySet<Guid> ClusterIds,
    IReadOnlySet<Guid> DestinationIds)
{
    public static readonly GatewayPayloadIds Empty = new(
        new HashSet<Guid>(), new HashSet<Guid>(), new HashSet<Guid>());

    public static GatewayPayloadIds From(GatewaySnapshotDocument? document)
    {
        if (document is null)
        {
            return Empty;
        }

        var routes = new HashSet<Guid>();
        var clusters = new HashSet<Guid>();
        var destinations = new HashSet<Guid>();

        foreach (var route in document.Routes)
        {
            if (Guid.TryParse(route.RouteId.AsSpan("route:".Length), out var routeId))
            {
                routes.Add(routeId);
            }
        }

        foreach (var cluster in document.Clusters)
        {
            if (Guid.TryParse(cluster.ClusterId.AsSpan("cluster:".Length), out var clusterId))
            {
                clusters.Add(clusterId);
            }

            foreach (var key in cluster.Destinations.Keys)
            {
                if (Guid.TryParse(key.AsSpan("dest:".Length), out var destId))
                {
                    destinations.Add(destId);
                }
            }
        }

        return new GatewayPayloadIds(routes, clusters, destinations);
    }
}

/// <summary>四类对象的字段级差异计算；只做纯比较，不访问数据库。</summary>
public static class GatewayChangesetDiff
{
    private static readonly string[] KindOrder = ["application", "cluster", "destination", "route"];

    // 进入运行载荷的字段；显示名、说明、名称只用于管理面展示，不算运行面影响。
    private static readonly HashSet<string> ApplicationRuntimeFields = ["enabled"];
    private static readonly HashSet<string> ClusterRuntimeFields = ["enabled", "yarp"];
    private static readonly HashSet<string> DestinationRuntimeFields = ["address", "host", "metadata", "enabled"];
    private static readonly HashSet<string> RouteRuntimeFields =
    [
        "clusterId", "protection", "resourceIdentifier", "requiredScopes", "stripAuthorization",
        "hosts", "pathPrefix", "pathPattern", "stripPrefix", "methods", "order", "yarp", "enabled",
    ];

    public static List<GatewayChangeEntry> Compute(
        GatewayBaselineDocument baseline,
        IReadOnlyList<GatewayApplication> applications,
        IReadOnlyList<GatewayRoute> routes,
        IReadOnlyList<GatewayCluster> clusters,
        IReadOnlyList<GatewayDestination> destinations,
        GatewayPayloadIds liveIds,
        GatewayPayloadIds draftIds)
    {
        var baselineAppIds = baseline.Applications.Select(x => x.Id).ToHashSet();
        var baselineRouteById = baseline.Routes.ToDictionary(x => x.Id);
        var baselineClusterNames = baseline.Clusters.ToDictionary(x => x.Id, x => x.Name);
        var currentClusterNames = clusters.ToDictionary(x => x.Id, x => x.Name);

        // 参与转发的路由所属的应用：应用条目的运行面影响判定依据。
        var activeApplicationIds = routes.Where(x => liveIds.RouteIds.Contains(x.Id) || draftIds.RouteIds.Contains(x.Id))
            .Select(x => x.ApplicationId)
            .Concat(baseline.Routes.Where(x => liveIds.RouteIds.Contains(x.Id) || draftIds.RouteIds.Contains(x.Id))
                .Select(x => x.ApplicationId))
            .ToHashSet();

        var changes = new List<GatewayChangeEntry>();
        var currentAppIds = new HashSet<Guid>();
        foreach (var app in applications)
        {
            currentAppIds.Add(app.Id);
            var fields = new FieldBuilder();
            var old = baseline.Applications.FirstOrDefault(x => x.Id == app.Id);
            fields.Text("name", "名称", old?.Name, app.Name);
            fields.Text("displayName", "显示名称", old?.DisplayName, app.DisplayName);
            fields.Text("description", "描述", old?.Description, app.Description);
            fields.Flag("enabled", "启用", old?.Enabled, app.Enabled);
            AddChange(changes, "application", old?.Id, app.Id, old?.Name, app.Name,
                old?.DisplayName, app.DisplayName, fields,
                old is null, ImpactBy(activeApplicationIds.Contains(app.Id), app.Enabled, old is not null,
                    fields.HasAny(ApplicationRuntimeFields), old is null));
        }

        foreach (var old in baseline.Applications.Where(x => !currentAppIds.Contains(x.Id)))
        {
            var fields = new FieldBuilder();
            fields.Text("name", "名称", old.Name, null);
            fields.Text("displayName", "显示名称", old.DisplayName, null);
            fields.Text("description", "描述", old.Description, null);
            fields.Flag("enabled", "启用", old.Enabled, null);
            AddChange(changes, "application", old.Id, null, old.Name, null,
                old.DisplayName, null, fields, isAdded: false,
                ImpactBy(activeApplicationIds.Contains(old.Id), null, wasPresent: true,
                    fields.HasAny(ApplicationRuntimeFields), entersOrLeavesPayload: true));
        }

        var currentClusterIds = new HashSet<Guid>();
        foreach (var cluster in clusters)
        {
            currentClusterIds.Add(cluster.Id);
            var old = baseline.Clusters.FirstOrDefault(x => x.Id == cluster.Id);
            var fields = new FieldBuilder();
            fields.Text("name", "名称", old?.Name, cluster.Name);
            fields.Text("displayName", "显示名称", old?.DisplayName, cluster.DisplayName);
            fields.Text("description", "描述", old?.Description, cluster.Description);
            fields.Flag("enabled", "启用", old?.Enabled, cluster.Enabled);
            fields.Json("yarp", "YARP 扩展", old?.Yarp, cluster.YarpJson);
            AddChange(changes, "cluster", old?.Id, cluster.Id, old?.Name, cluster.Name,
                old?.DisplayName, cluster.DisplayName, fields,
                old is null, ImpactBy(liveIds.ClusterIds.Contains(cluster.Id) || draftIds.ClusterIds.Contains(cluster.Id),
                    cluster.Enabled, old is not null, fields.HasAny(ClusterRuntimeFields), old is null));
        }

        foreach (var old in baseline.Clusters.Where(x => !currentClusterIds.Contains(x.Id)))
        {
            var fields = new FieldBuilder();
            fields.Text("name", "名称", old.Name, null);
            fields.Text("displayName", "显示名称", old.DisplayName, null);
            fields.Text("description", "描述", old.Description, null);
            fields.Flag("enabled", "启用", old.Enabled, null);
            fields.Json("yarp", "YARP 扩展", old.Yarp, null);
            AddChange(changes, "cluster", old.Id, null, old.Name, null,
                old.DisplayName, null, fields, isAdded: false,
                ImpactBy(liveIds.ClusterIds.Contains(old.Id), null, wasPresent: true,
                    fields.HasAny(ClusterRuntimeFields), entersOrLeavesPayload: true));
        }

        var currentDestinationIds = new HashSet<Guid>();
        foreach (var destination in destinations)
        {
            currentDestinationIds.Add(destination.Id);
            var old = baseline.Destinations.FirstOrDefault(x => x.Id == destination.Id);
            var fields = new FieldBuilder();
            fields.Text("name", "名称", old?.Name, destination.Name);
            fields.Text("address", "地址", old?.Address, destination.Address);
            fields.Text("host", "Host 覆盖", old?.Host, destination.Host);
            fields.Json("metadata", "Metadata", old?.Metadata, destination.MetadataJson);
            fields.Flag("enabled", "启用", old?.Enabled, destination.Enabled);
            AddChange(changes, "destination", old?.Id, destination.Id, old?.Name, destination.Name,
                old?.Name, destination.Name, fields,
                old is null, ImpactBy(liveIds.DestinationIds.Contains(destination.Id)
                    || draftIds.DestinationIds.Contains(destination.Id), destination.Enabled, old is not null,
                    fields.HasAny(DestinationRuntimeFields), old is null));
        }

        foreach (var old in baseline.Destinations.Where(x => !currentDestinationIds.Contains(x.Id)))
        {
            var fields = new FieldBuilder();
            fields.Text("name", "名称", old.Name, null);
            fields.Text("address", "地址", old.Address, null);
            fields.Text("host", "Host 覆盖", old.Host, null);
            fields.Json("metadata", "Metadata", old.Metadata, null);
            fields.Flag("enabled", "启用", old.Enabled, null);
            AddChange(changes, "destination", old.Id, null, old.Name, null,
                old.Name, null, fields, isAdded: false,
                ImpactBy(liveIds.DestinationIds.Contains(old.Id), null, wasPresent: true,
                    fields.HasAny(DestinationRuntimeFields), entersOrLeavesPayload: true));
        }

        var currentRouteIds = new HashSet<Guid>();
        foreach (var route in routes)
        {
            currentRouteIds.Add(route.Id);
            var old = baselineRouteById.GetValueOrDefault(route.Id);
            var fields = new FieldBuilder();
            fields.Text("name", "名称", old?.Name, route.Name);
            fields.Text("displayName", "显示名称", old?.DisplayName, route.DisplayName);
            fields.Reference("clusterId", "上游集群", old?.ClusterId, route.ClusterId,
                id => id.HasValue ? baselineClusterNames.GetValueOrDefault(id.Value) : null,
                id => id.HasValue ? currentClusterNames.GetValueOrDefault(id.Value) : null);
            fields.Text("protection", "保护类型", old?.Protection, route.Protection);
            fields.Text("resourceIdentifier", "业务资源", old?.ResourceIdentifier, route.ResourceIdentifier);
            fields.List("requiredScopes", "必需 Scope", old?.RequiredScopes, route.RequiredScopes);
            fields.Flag("stripAuthorization", "剥离 Authorization", old?.StripAuthorization, route.StripAuthorization);
            fields.List("hosts", "Host 匹配", old?.Hosts, route.Hosts);
            fields.Text("pathPrefix", "路径前缀", old?.PathPrefix, route.PathPrefix);
            fields.Text("pathPattern", "路径模式", old?.PathPattern, route.PathPattern);
            fields.Flag("stripPrefix", "剥离路径前缀", old?.StripPrefix, route.StripPrefix);
            fields.List("methods", "方法", old?.Methods, route.Methods);
            fields.Number("order", "顺序", old?.Order, route.Order);
            fields.Json("yarp", "YARP 扩展", old?.Yarp, route.YarpJson);
            fields.Flag("enabled", "启用", old?.Enabled, route.Enabled);
            AddChange(changes, "route", old?.Id, route.Id, old?.Name, route.Name,
                old?.DisplayName, route.DisplayName, fields,
                old is null, ImpactBy(liveIds.RouteIds.Contains(route.Id) || draftIds.RouteIds.Contains(route.Id),
                    route.Enabled, old is not null, fields.HasAny(RouteRuntimeFields), old is null));
        }

        foreach (var old in baseline.Routes.Where(x => !currentRouteIds.Contains(x.Id)))
        {
            var fields = new FieldBuilder();
            fields.Text("name", "名称", old.Name, null);
            fields.Text("displayName", "显示名称", old.DisplayName, null);
            fields.Reference("clusterId", "上游集群", old.ClusterId, null,
                id => id.HasValue ? baselineClusterNames.GetValueOrDefault(id.Value) : null, _ => null);
            fields.Text("protection", "保护类型", old.Protection, null);
            fields.Text("resourceIdentifier", "业务资源", old.ResourceIdentifier, null);
            fields.List("requiredScopes", "必需 Scope", old.RequiredScopes, null);
            fields.Flag("stripAuthorization", "剥离 Authorization", old.StripAuthorization, null);
            fields.List("hosts", "Host 匹配", old.Hosts, null);
            fields.Text("pathPrefix", "路径前缀", old.PathPrefix, null);
            fields.Text("pathPattern", "路径模式", old.PathPattern, null);
            fields.Flag("stripPrefix", "剥离路径前缀", old.StripPrefix, null);
            fields.List("methods", "方法", old.Methods, null);
            fields.Number("order", "顺序", old.Order, null);
            fields.Json("yarp", "YARP 扩展", old.Yarp, null);
            fields.Flag("enabled", "启用", old.Enabled, null);
            AddChange(changes, "route", old.Id, null, old.Name, null,
                old.DisplayName, null, fields, isAdded: false,
                ImpactBy(liveIds.RouteIds.Contains(old.Id), null, wasPresent: true,
                    fields.HasAny(RouteRuntimeFields), entersOrLeavesPayload: true));
        }

        return changes
            .OrderBy(x => Array.IndexOf(KindOrder, x.Kind))
            .ThenBy(x => x.Name, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// 运行面影响：对象在载荷中且变更了运行字段，或对象进入/离开载荷；
    /// 仅管理字段变化返回“仅管理字段”。
    /// </summary>
    private static (bool Impact, string? Reason) ImpactBy(
        bool inPayload,
        bool? currentEnabled,
        bool wasPresent,
        bool runtimeFieldsChanged,
        bool entersOrLeavesPayload)
    {
        if (!inPayload)
        {
            if (currentEnabled == false)
            {
                return (false, "已停用");
            }

            return wasPresent ? (false, "已停止转发") : (false, "尚未参与转发");
        }

        if (entersOrLeavesPayload || runtimeFieldsChanged)
        {
            return (true, null);
        }

        return (false, "仅管理字段");
    }

    private static void AddChange(
        List<GatewayChangeEntry> changes,
        string kind,
        Guid? oldId,
        Guid? currentId,
        string? oldName,
        string? currentName,
        string? oldDisplayName,
        string? currentDisplayName,
        FieldBuilder fields,
        bool isAdded,
        (bool Impact, string? Reason) impact)
    {
        if (fields.Count == 0)
        {
            return;
        }

        var operation = isAdded ? "added" : currentId is null ? "removed" : "updated";
        changes.Add(new GatewayChangeEntry(
            kind,
            currentId ?? oldId!.Value,
            currentName ?? oldName ?? string.Empty,
            currentDisplayName ?? oldDisplayName ?? string.Empty,
            operation,
            fields.Build(),
            impact.Impact,
            impact.Reason));
    }

    private sealed class FieldBuilder
    {
        private readonly List<GatewayFieldChange> _fields = [];

        public int Count => _fields.Count;

        public void Text(string field, string label, string? old, string? current)
        {
            if (!string.Equals(old, current, StringComparison.Ordinal))
            {
                _fields.Add(new GatewayFieldChange(field, label, old, current));
            }
        }

        public void Flag(string field, string label, bool? old, bool? current)
        {
            if (old != current)
            {
                _fields.Add(new GatewayFieldChange(field, label, Format(old), Format(current)));
            }
        }

        public void Number(string field, string label, int? old, int? current)
        {
            if (old != current)
            {
                _fields.Add(new GatewayFieldChange(field, label, old?.ToString(), current?.ToString()));
            }
        }

        public void List(string field, string label, IReadOnlyList<string>? old, IReadOnlyList<string>? current)
        {
            var oldValue = Format(old);
            var currentValue = Format(current);
            if (!string.Equals(oldValue, currentValue, StringComparison.Ordinal))
            {
                _fields.Add(new GatewayFieldChange(field, label, oldValue, currentValue));
            }
        }

        public void Json(string field, string label, string? old, string? current)
        {
            if (JsonEquals(old, current))
            {
                return;
            }

            _fields.Add(new GatewayFieldChange(field, label, Compact(old), Compact(current)));
        }

        public void Reference(
            string field,
            string label,
            Guid? oldId,
            Guid? currentId,
            Func<Guid?, string?> oldName,
            Func<Guid?, string?> currentName)
        {
            if (oldId == currentId)
            {
                return;
            }

            _fields.Add(new GatewayFieldChange(
                field,
                label,
                oldId is null ? null : oldName(oldId) ?? oldId.ToString(),
                currentId is null ? null : currentName(currentId) ?? currentId.ToString()));
        }

        public List<GatewayFieldChange> Build() => _fields;

        public bool HasAny(IReadOnlySet<string> fieldNames)
            => _fields.Any(field => fieldNames.Contains(field.Field));

        private static string? Format(bool? value) => value switch
        {
            true => "启用",
            false => "停用",
            null => null,
        };

        private static string? Format(IReadOnlyList<string>? values)
            => values is null || values.Count == 0
                ? null
                : string.Join("、", values.OrderBy(x => x, StringComparer.Ordinal));

        private static bool JsonEquals(string? left, string? right)
        {
            if (string.Equals(left, right, StringComparison.Ordinal))
            {
                return true;
            }

            try
            {
                return JsonNode.DeepEquals(
                    left is null ? null : JsonNode.Parse(left),
                    right is null ? null : JsonNode.Parse(right));
            }
            catch
            {
                return false;
            }
        }

        private static string? Compact(string? json)
        {
            if (json is null || json == "{}")
            {
                return null;
            }

            try
            {
                return JsonNode.Parse(json)?.ToJsonString();
            }
            catch
            {
                return json;
            }
        }
    }
}
