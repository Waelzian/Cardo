using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;
using Cardo.Shared;

namespace Cardo.GatewayControl.Compilation;

public sealed partial class GatewayCompiler
{
    private static void DetectCertificateSniConflicts(CompileContext context)
    {
        var server = context.Input.CertificateBindings
            .Where(x => x.Usage == CertificateUsages.Server)
            .ToList();

        for (var i = 0; i < server.Count; i++)
        {
            for (var j = i + 1; j < server.Count; j++)
            {
                var left = server[i];
                var right = server[j];

                if (!left.Snis.Any(a => right.Snis.Any(b =>
                        CertificateCoverage.Intersects(a, b))))
                {
                    continue;
                }

                context.Block(
                    "sni_conflict",
                    $"证书 {left.Name} 与 {right.Name} 的 SNI 重叠；同一 SNI 只能绑定一张服务端证书。",
                    SnapshotResourceKinds.Ssl,
                    left.Id.ToString(),
                    left.Name);
            }
        }
    }

    private static void DetectGlobalPluginConflicts(
        CompileContext context,
        IReadOnlyList<GatewayRoute> routes)
    {
        if (context.Input.GlobalPlugins is not { } global)
        {
            return;
        }

        var globalNames = RouteModelJson.ParsePlugins(global.Plugins)
            .Select(x => x.Key)
            .ToHashSet(StringComparer.Ordinal);

        if (globalNames.Count == 0)
        {
            return;
        }

        foreach (var route in routes.Where(x => x.Kind == RouteKinds.Http))
        {
            var conflicts = RouteModelJson.ParsePlugins(route.Plugins)
                .Select(x => x.Key)
                .Where(globalNames.Contains)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            if (conflicts.Count == 0)
            {
                continue;
            }

            context.Block(
                "global_plugin_conflict",
                $"路由 {route.Name} 与全局插件同时配置了 {string.Join('、', conflicts)}；"
                + "APISIX 会执行两份，必须只保留一处。",
                "route",
                route.Id.ToString(),
                route.Name);
        }
    }

    private static void WarnMissingCertificateCoverage(
        CompileContext context,
        IReadOnlyList<GatewayRoute> routes)
    {
        var now = DateTimeOffset.UtcNow;
        var serverSnis = context.Input.CertificateBindings
            .Where(x => x.Usage == CertificateUsages.Server
                        && (x.AppliedMaterialVersion > 0
                            || x.Status == CertificateBindingStatuses.Applied))
            .Where(binding => context.Certificates.TryGetValue(binding.CertificateId, out var certificate)
                              && certificate.ExpiresAt is { } expiresAt
                              && expiresAt > now
                              && (certificate.Status is CertificateStatuses.Issued
                                  or CertificateStatuses.Expiring))
            .SelectMany(x => x.Snis)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var route in routes.Where(x => x.Kind == RouteKinds.Http && x.Hosts.Count > 0))
        {
            var missing = CertificateCoverage.UncoveredHosts(route.Hosts, serverSnis);

            if (missing.Count > 0)
            {
                context.Warn(
                    $"接入规则 {route.Name} 的 Host {string.Join('、', missing)} 没有服务端证书覆盖。");
            }
        }
    }

    private static void DetectConflicts(CompileContext context, IReadOnlyList<GatewayRoute> routes)
    {
        var httpRoutes = routes
            .Where(x => x.Kind == RouteKinds.Http)
            .Select(route => new
            {
                Route = route,
                PathSpecs = RouteModelJson.ParsePaths(route.Paths),
                Paths = RouteModelJson.ParsePaths(route.Paths)
                    .Select(x => $"{x.Type}:{x.Value}")
                    .OrderBy(x => x, StringComparer.Ordinal)
                    .ToList(),
                Hosts = route.Hosts.ToHashSet(StringComparer.OrdinalIgnoreCase),
                Methods = route.Methods.ToHashSet(StringComparer.OrdinalIgnoreCase),
            })
            .ToList();

        foreach (var group in httpRoutes.GroupBy(x => (
                     string.Join('\n', x.Paths),
                     string.Join('\n', x.Hosts.OrderBy(h => h, StringComparer.OrdinalIgnoreCase)),
                     string.Join('\n', x.Methods.OrderBy(m => m, StringComparer.Ordinal)))))
        {
            var items = group.ToList();

            if (items.Count > 1)
            {
                context.Block(
                    "route_conflict",
                    $"路由 {items[0].Route.Name} 与 {items[1].Route.Name} 的 Host、路径与方法完全相同。",
                    "route",
                    items[0].Route.Id.ToString(),
                    items[0].Route.Name);
            }
        }

        var regexRoutes = httpRoutes
            .Where(x => x.PathSpecs.Any(path => RoutePathTypes.IsRegexLike(path.Type)))
            .ToList();

        foreach (var group in regexRoutes.GroupBy(x => x.Route.Priority))
        {
            if (group.Count() <= 1)
            {
                continue;
            }

            foreach (var item in group)
            {
                context.Block(
                    "regex_priority_duplicate",
                    $"正则或参数化路由 {item.Route.Name} 的 priority={item.Route.Priority} 与其他路由重复；共用 /* 时必须唯一。",
                    "route",
                    item.Route.Id.ToString(),
                    item.Route.Name);
            }
        }

        foreach (var item in httpRoutes)
        {
            foreach (var other in httpRoutes.Where(x => x.Route.Id != item.Route.Id))
            {
                if (item.Route.Id.CompareTo(other.Route.Id) > 0
                    || !MethodsIntersect(item.Methods, other.Methods)
                    || !HostsIntersect(item.Hosts, other.Hosts))
                {
                    continue;
                }

                var prefixes = item.PathSpecs
                    .Where(path => path.Type == RoutePathTypes.Prefix)
                    .Select(path => path.Value)
                    .ToList();
                var otherPrefixes = other.PathSpecs
                    .Where(path => path.Type == RoutePathTypes.Prefix)
                    .Select(path => path.Value)
                    .ToList();

                if (prefixes.Count > 0
                    && otherPrefixes.Count > 0
                    && prefixes.Any(left => otherPrefixes.Any(right => PathsOverlap(left, right))))
                {
                    context.Warn($"路由 {item.Route.Name} 与 {other.Route.Name} 的前缀重叠，实际匹配由 priority 决定。");
                }

                if (item.Hosts.Any(IsWildcard) || other.Hosts.Any(IsWildcard))
                {
                    context.Warn($"路由 {item.Route.Name} 与 {other.Route.Name} 的 Host 通配可能重叠。");
                }
            }
        }

        foreach (var group in routes
                     .Where(x => x.Kind == RouteKinds.Stream)
                     .GroupBy(x => new
                     {
                         x.ServerPort,
                         x.ServerAddr,
                         Sni = x.Sni ?? string.Empty,
                         Snis = string.Join(",", x.Snis.OrderBy(s => s, StringComparer.Ordinal).ToArray()),
                     })
                     .Where(x => x.Count() > 1))
        {
            var items = group.ToList();
            context.Block(
                "stream_route_conflict",
                $"L4 路由 {items[0].Name} 与 {items[1].Name} 的监听与 SNI 匹配完全相同。",
                "route",
                items[0].Id.ToString(),
                items[0].Name);
        }
    }
}
