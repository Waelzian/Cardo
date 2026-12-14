using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;

namespace Cardo.GatewayControl.Services;

/// <summary>路由实体的响应组装；持久化 JSON 损坏时返回明确错误而不是空集合。</summary>
public static class RouteResponseMapper
{
    public static RouteResponse ToResponse(
        CardoDbContext db,
        GatewayRoute route,
        IReadOnlyList<GatewayRoute> siblings,
        IReadOnlyList<string>? serverSnis = null)
    {
        RouteModelValidation.EnsureValid(route);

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

        warnings = [.. warnings, .. PluginWarnings(plugins)];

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

    /// <summary>目录外字段只警告不阻断：APISIX 不拒绝未声明字段，拼错时不会报错。</summary>
    private static IReadOnlyList<string> PluginWarnings(JsonObject plugins)
    {
        var warnings = new List<string>();

        foreach (var pair in plugins)
        {
            if (pair.Value is not JsonObject instance)
            {
                continue;
            }

            var unknown = PluginValidator.UnknownFields(pair.Key, instance);

            if (unknown.Count > 0)
            {
                warnings.Add(
                    $"插件 {pair.Key} 的字段 {string.Join("、", unknown)} 不在面板目录内，APISIX 可能忽略。");
            }
        }

        return warnings;
    }
}
