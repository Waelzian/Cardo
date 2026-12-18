using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Models;
using Cardo.Shared;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Infrastructure;

/// <summary>路由保存期规则：kind、匹配、保护类型、方法级 Scope、分流、绑定与插件。</summary>
public static partial class RouteRules
{
    private static readonly string[] AllowedMethods =
        ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS", "TRACE", "CONNECT"];

    public static RouteValues Validate(
        RouteUpsertRequest request,
        GatewayApplication application,
        GatewayUpstreamCluster cluster,
        CatalogResource? resource,
        GatewayControl.Stores.PluginSchemaSet pluginSchemas,
        PluginPolicySnapshot policy,
        string identityMode)
    {
        var kind = string.IsNullOrWhiteSpace(request.Kind) ? RouteKinds.Http : request.Kind.Trim().ToLowerInvariant();

        if (!RouteKinds.IsValid(kind))
        {
            throw BusinessErrorException.Invalid("invalid_route_kind", "路由类型只能是 http 或 stream。");
        }

        var name = GatewayValidation.RequiredText(request.Name, 100, "路由名称");
        var protection = RouteProtections.Normalize(request.Protection);
        var paths = NormalizePaths(request.Paths);
        var vars = NormalizeConditions(request.Vars, "路由条件");
        var hosts = NormalizeHosts(request.Hosts);
        var methods = NormalizeMethods(request.Methods);
        var remoteAddrs = NormalizeCidrs(request.RemoteAddrs, "来源网段");
        var methodScopes = NormalizeMethodScopes(request.MethodScopes);
        var trafficSplit = NormalizeTrafficSplit(request.TrafficSplit);
        var binding = NormalizeBinding(request.ConsumerBinding);

        if (kind == RouteKinds.Stream)
        {
            ValidateStream(request, protection, paths, vars, hosts, methods, methodScopes, trafficSplit, binding);
        }
        else
        {
            ValidateHttp(
                request,
                application,
                cluster,
                resource,
                protection,
                paths,
                vars,
                methods,
                methodScopes,
                identityMode);
        }

        var plugins = PluginValidator.ValidateAndNormalize(
            request.Plugins?.ToJsonString(),
            new PluginValidationContext(
                kind == RouteKinds.Stream ? PluginPositions.Stream : PluginPositions.Route,
                protection == RouteProtections.ApiKey,
                cluster.Scheme,
                pluginSchemas.Select(kind == RouteKinds.Stream),
                policy,
                RouteAuthPlanes.Resolve(identityMode, protection)));

        var sni = request.Sni?.Trim().ToLowerInvariant();

        if (sni is not null && !GatewayValidation.IsCertificateHostname(sni))
        {
            throw BusinessErrorException.Invalid("invalid_sni", "L4 SNI 必须是合法主机名。");
        }

        return new RouteValues(
            kind,
            application.Id,
            name,
            GatewayValidation.OptionalText(request.Description, 500, "路由描述"),
            hosts,
            paths,
            vars,
            remoteAddrs,
            methods,
            methodScopes,
            request.Priority,
            request.EnableWebsocket,
            protection,
            request.UpstreamClusterId ?? cluster.Id,
            trafficSplit,
            kind == RouteKinds.Stream ? null : binding,
            request.ServerAddr?.Trim(),
            request.ServerPort,
            request.RemoteAddr?.Trim(),
            sni,
            NormalizeSnis(request.Snis),
            request.TlsPassthrough,
            plugins);
    }

    /// <summary>同一部署内 Host、路径、方法完全相同的启用路由阻断；正则路由 priority 必须唯一。</summary>
    public static void EnsureNoBlockingConflict(
        Guid? excludeRouteId,
        RouteValues values,
        IReadOnlyList<GatewayRoute> routes,
        bool selfEnabled = true,
        Guid? currentEnvironmentId = null)
    {
        if (!selfEnabled || values.Kind != RouteKinds.Http)
        {
            return;
        }

        var pathKey = PathKey(values.Paths);

        foreach (var other in routes.Where(x => x.Id != excludeRouteId
                                                && x.Enabled
                                                && x.Kind == RouteKinds.Http))
        {
            var otherPaths = RouteModelJson.ParsePaths(other.Paths);

            if (pathKey == PathKey(otherPaths)
                && values.Hosts.SetEquals(other.Hosts)
                && values.Methods.SetEquals(other.Methods))
            {
                var sameEnv = currentEnvironmentId is null || other.EnvironmentId == currentEnvironmentId;
                throw BusinessErrorException.Conflict(
                    "route_conflict",
                    sameEnv
                        ? $"路由 {other.Name} 的 Host、路径与方法完全相同。"
                        : "与当前物理网关上已有路由的 Host、路径与方法冲突。");
            }
        }

        if (values.Paths.Any(x => RoutePathTypes.IsRegexLike(x.Type)))
        {
            var duplicate = routes.FirstOrDefault(x => x.Id != excludeRouteId
                                                       && x.Enabled
                                                       && x.Priority == values.Priority
                                                       && RouteModelJson.ParsePaths(x.Paths)
                                                           .Any(p => RoutePathTypes.IsRegexLike(p.Type)));

            if (duplicate is not null)
            {
                var sameEnv = currentEnvironmentId is null || duplicate.EnvironmentId == currentEnvironmentId;
                throw BusinessErrorException.Conflict(
                    "regex_priority_duplicate",
                    sameEnv
                        ? $"正则或参数化路由必须使用唯一 priority；{duplicate.Name} 已使用 {values.Priority}。"
                        : $"正则或参数化路由 priority {values.Priority} 已被当前物理网关上的其他规则占用。");
            }
        }
    }

    public static IReadOnlyList<string> Warnings(
        RouteValues values,
        Guid? excludeRouteId,
        IReadOnlyList<GatewayRoute> routes)
    {
        var warnings = new List<string>();

        foreach (var other in routes.Where(x => x.Id != excludeRouteId
                                                && x.Enabled
                                                && x.Kind == values.Kind))
        {
            var otherPaths = RouteModelJson.ParsePaths(other.Paths);

            if (values.Kind == RouteKinds.Stream)
            {
                if (values.ServerPort == other.ServerPort
                    && string.Equals(values.ServerAddr, other.ServerAddr, StringComparison.Ordinal)
                    && SniKey(values.Sni, values.Snis) == SniKey(other.Sni, other.Snis))
                {
                    warnings.Add($"L4 路由 {other.Name} 使用相同的监听端口与 SNI 匹配。");
                }

                continue;
            }

            if (!MethodsIntersect(values.Methods, other.Methods)
                || !HostsIntersect(values.Hosts, other.Hosts))
            {
                continue;
            }

            var prefixes = values.Paths
                .Where(x => x.Type == RoutePathTypes.Prefix)
                .Select(x => x.Value)
                .ToList();
            var otherPrefixes = otherPaths
                .Where(x => x.Type == RoutePathTypes.Prefix)
                .Select(x => x.Value)
                .ToList();

            if (prefixes.Any(left => otherPrefixes.Any(right => PathsOverlap(left, right))))
            {
                warnings.Add($"前缀与路由 {other.Name} 重叠，实际匹配由 priority 决定。");
            }

            if (values.Hosts.Any(IsWildcard) || other.Hosts.Any(IsWildcard))
            {
                warnings.Add($"Host 通配与路由 {other.Name} 可能重叠。");
            }

            if (values.Paths.Any(x => RoutePathTypes.IsRegexLike(x.Type))
                && otherPaths.Any(x => RoutePathTypes.IsRegexLike(x.Type)))
            {
                warnings.Add($"路由 {other.Name} 同样使用 /* 正则匹配，实际匹配由 priority 决定。");
            }
        }

        return warnings.Distinct(StringComparer.Ordinal).ToList();
    }

    public static string SerializePlugins(JsonObject plugins) => plugins.ToJsonString();

    public static bool IsWildcard(string host) => host.StartsWith("*.", StringComparison.Ordinal);
}

public sealed record RouteValues(
    string Kind,
    Guid ApplicationId,
    string Name,
    string? Description,
    HashSet<string> Hosts,
    IReadOnlyList<RoutePathSpec> Paths,
    IReadOnlyList<RouteConditionSpec> Vars,
    HashSet<string> RemoteAddrs,
    HashSet<string> Methods,
    IReadOnlyDictionary<string, IReadOnlyList<string>> MethodScopes,
    int Priority,
    bool EnableWebsocket,
    string Protection,
    Guid UpstreamClusterId,
    TrafficSplitSpec TrafficSplit,
    ConsumerBindingSpec? ConsumerBinding,
    string? ServerAddr,
    int? ServerPort,
    string? RemoteAddr,
    string? Sni,
    HashSet<string> Snis,
    bool TlsPassthrough,
    JsonObject Plugins);
