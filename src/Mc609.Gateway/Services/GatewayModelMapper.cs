using System.Text.Json;
using Mc609.Data.Entities;
using Mc609.Gateway.Configuration;
using Mc609.Gateway.Models;

namespace Mc609.Gateway.Services;

public static class GatewayModelMapper
{
    public static GatewayApplicationSummary ToSummary(GatewayApplication application)
        => new(
            application.Id,
            application.Name,
            application.DisplayName,
            application.Enabled,
            application.Routes.Count,
            application.Routes.Count(route => route.Protection == GatewayProtections.Bearer),
            application.Routes.Count(route => route.Protection == GatewayProtections.Session),
            application.Routes.Count(route => route.Protection == GatewayProtections.Public),
            application.UpdatedAt);

    public static GatewayRouteSummary ToSummary(
        GatewayRoute route,
        GatewayApplication application,
        GatewayCluster cluster)
        => new(
            route.Id,
            application.Id,
            application.Name,
            cluster.Id,
            cluster.Name,
            cluster.DisplayName,
            route.Name,
            route.DisplayName,
            route.Protection,
            route.ResourceIdentifier,
            route.RequiredScopes,
            route.StripAuthorization,
            route.Hosts,
            route.PathPrefix,
            route.PathPattern,
            route.StripPrefix,
            route.Methods,
            route.Order,
            route.Enabled,
            route.UpdatedAt,
            GatewayYarpExtensionParser.ParseMetadataOnly(route.YarpJson, $"路由 {route.Name}"));

    public static GatewayDestinationSummary ToSummary(GatewayDestination destination)
        => new(
            destination.Id,
            destination.ClusterId,
            destination.Name,
            destination.Address,
            destination.Host,
            destination.Enabled,
            destination.UpdatedAt,
            GatewayYarpExtensionParser.ParseDestinationMetadata(
                destination.MetadataJson,
                $"目标实例 {destination.Name}"));

    public static GatewayClusterSummary ToSummary(
        GatewayCluster cluster,
        int routeCount)
        => new(
            cluster.Id,
            cluster.Name,
            cluster.DisplayName,
            cluster.Enabled,
            cluster.Destinations.Count,
            cluster.Destinations.Count(destination => destination.Enabled),
            routeCount,
            cluster.UpdatedAt);

    /// <summary>把表单 metadata 写成 yarp 扩展 JSON；阶段 4 只允许 metadata。</summary>
    public static string BuildYarpJson(IReadOnlyDictionary<string, string>? metadata)
    {
        var cleaned = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in metadata ?? new Dictionary<string, string>())
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            cleaned[key.Trim()] = value ?? string.Empty;
        }

        return JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["metadata"] = cleaned,
        });
    }

    public static string BuildMetadataJson(IReadOnlyDictionary<string, string>? metadata)
    {
        var cleaned = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in metadata ?? new Dictionary<string, string>())
        {
            if (!string.IsNullOrWhiteSpace(key))
            {
                cleaned[key.Trim()] = value ?? string.Empty;
            }
        }

        return JsonSerializer.Serialize(cleaned);
    }

    public static IReadOnlyDictionary<string, string> ParseMetadataJson(string json)
        => string.IsNullOrWhiteSpace(json)
            ? new Dictionary<string, string>()
            : JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? [];
}
