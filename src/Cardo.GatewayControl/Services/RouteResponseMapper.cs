using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;

namespace Cardo.GatewayControl.Services;

/// <summary>路由实体的响应组装；JSON 字段解析失败时退化为空集合。</summary>
public static class RouteResponseMapper
{
    public static RouteResponse ToResponse(
        CardoDbContext db,
        GatewayRoute route,
        IReadOnlyList<GatewayRoute> siblings,
        IReadOnlyList<string>? serverSnis = null)
    {
        var plugins = RouteModelJson.ParsePlugins(route.Plugins);
        var paths = RouteModelJson.ParsePaths(route.Paths)
            .Select(x => new RoutePathRequest(x.Value, x.Type))
            .ToList();
        var vars = RouteModelJson.ParseConditions(route.Vars)
            .Select(x => new RouteConditionRequest(x.Subject, x.Operator, x.Values))
            .ToList();
        var methodScopes = RouteModelJson.ParseMethodScopes(route.MethodScopes);
        var split = RouteModelJson.ParseTrafficSplit(route.TrafficSplit);

        var values = new RouteValues(
            route.Kind,
            route.ApplicationId,
            route.Name,
            route.Description,
            route.Hosts.ToHashSet(StringComparer.OrdinalIgnoreCase),
            paths.Select(x => new RoutePathSpec(x.Value, x.Type)).ToList(),
            vars.Select(x => new RouteConditionSpec(x.Subject, x.Operator, x.Values ?? [])).ToList(),
            route.RemoteAddrs.ToHashSet(StringComparer.Ordinal),
            route.Methods.ToHashSet(StringComparer.OrdinalIgnoreCase),
            methodScopes,
            route.Priority,
            route.EnableWebsocket,
            route.Protection,
            route.UpstreamClusterId ?? Guid.Empty,
            split,
            null,
            route.ServerAddr,
            route.ServerPort,
            route.RemoteAddr,
            route.Sni,
            route.Snis.ToHashSet(StringComparer.OrdinalIgnoreCase),
            route.TlsPassthrough,
            plugins);

        var warnings = RouteRules.Warnings(values, route.Id, siblings);

        if (serverSnis is not null)
        {
            warnings = [.. warnings, .. CertificateCoverage.Warnings(values, serverSnis)];
        }

        return new RouteResponse(
            route.Id,
            route.DeploymentId,
            route.ApplicationId,
            route.Application?.Name ?? string.Empty,
            route.Kind,
            route.Name,
            route.Description,
            route.Hosts,
            paths,
            vars,
            route.RemoteAddrs,
            route.Methods,
            methodScopes,
            route.Priority,
            route.EnableWebsocket,
            route.Protection,
            route.UpstreamClusterId,
            route.UpstreamCluster?.Name ?? string.Empty,
            new TrafficSplitRequest(split.Rules
                .Select(rule => new TrafficSplitRuleRequest(
                    rule.Conditions
                        .Select(x => new RouteConditionRequest(x.Subject, x.Operator, x.Values))
                        .ToList(),
                    rule.Targets
                        .Select(x => new TrafficSplitTargetRequest(x.ClusterId, x.Weight))
                        .ToList()))
                .ToList()),
            RouteBindingService.ToResponse(route),
            route.ServerAddr,
            route.ServerPort,
            route.RemoteAddr,
            route.Sni,
            route.Snis,
            route.TlsPassthrough,
            plugins,
            route.Enabled,
            warnings,
            route.CreatedAt,
            route.UpdatedAt,
            RowVersion.Read(db, route));
    }
}
