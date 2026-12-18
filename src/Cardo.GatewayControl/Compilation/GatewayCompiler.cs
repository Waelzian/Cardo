using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;
using Cardo.Shared;

namespace Cardo.GatewayControl.Compilation;

/// <summary>
/// 把部署草稿编译为 APISIX 资源集合与 route_policies。稳定 ID、受管标签、
/// 系统插件、密文字段引用与规范化 hash 都在这一层产生。
/// </summary>
public sealed partial class GatewayCompiler
{
    public CompiledGateway Compile(GatewayCompileInput input)
    {
        var context = new CompileContext(input);
        var activeRoutes = input.Routes
            .Where(route => route.Enabled
                            && context.Applications.TryGetValue(route.ApplicationId, out var app)
                            && app.Enabled)
            .ToList();

        DetectConflicts(context, activeRoutes);
        DetectGlobalPluginConflicts(context, activeRoutes);
        DetectCertificateSniConflicts(context);
        WarnMissingCertificateCoverage(context, activeRoutes);

        var policies = new List<CompiledRoutePolicy>();

        foreach (var route in activeRoutes)
        {
            var application = context.Applications[route.ApplicationId];
            var invalidFields = RouteModelValidation.InvalidFields(route);

            if (invalidFields.Count > 0)
            {
                context.Block(
                    "route_json_invalid",
                    $"路由 {route.Name} 的字段 {string.Join("、", invalidFields)} JSON 损坏。",
                    "route",
                    route.Id.ToString(),
                    route.Name);
                continue;
            }

            if (route.UpstreamClusterId is not { } clusterId
                || !context.Clusters.TryGetValue(clusterId, out var upstream))
            {
                context.Block(
                    "missing_cluster",
                    $"路由 {route.Name} 的上游集群不存在。",
                    "route",
                    route.Id.ToString(),
                    route.Name);
                continue;
            }

            var policy = RouteCompiler.Compile(context, route, application, upstream);

            if (policy is not null)
            {
                policies.Add(policy);
            }
        }

        // 未启用路由引用或暂时没有路由的上游也要生成资源，否则快照/计数与草稿不一致。
        foreach (var cluster in input.Clusters)
        {
            if (cluster.Destinations.All(x => !x.Enabled))
            {
                context.Warn($"上游集群 {cluster.Name} 没有启用的目标实例，未生成运行配置。");
                continue;
            }

            context.EnsureUpstream(cluster);
        }

        GatewayObjectCompiler.CompileAll(context);
        PatchMerger.ApplyAll(context);
        NativeResourceCompiler.CompileAll(context);
        GatewayReferenceValidator.Validate(context);

        var resources = context.Resources
            .OrderBy(x => SnapshotResourceKinds.Order(x.Kind))
            .ThenBy(x => x.Kind, StringComparer.Ordinal)
            .ThenBy(x => x.ResourceId, StringComparer.Ordinal)
            .ToList();

        var hash = ComputeHash(resources);
        var baseline = GatewayBaseline.Build(input);

        return new CompiledGateway(
            resources,
            policies
                .OrderBy(x => x.RouteId, StringComparer.Ordinal)
                .ToList(),
            baseline,
            hash,
            context.Blocking,
            context.Warnings.Distinct(StringComparer.Ordinal).ToList());
    }

    internal static string ComputeHash(IReadOnlyList<CompiledResource> resources)
    {
        var text = string.Join('\n', resources.Select(x => $"{x.Kind}:{x.ResourceId}:{x.Hash}"));
        return ResourceNormalizer.HashText(text);
    }

    private static bool MethodsIntersect(ISet<string> left, IReadOnlyCollection<string> right)
        => left.Count == 0 || right.Count == 0 || left.Overlaps(right);

    private static bool HostsIntersect(ISet<string> left, IReadOnlyCollection<string> right)
    {
        if (left.Count == 0 || right.Count == 0)
        {
            return true;
        }

        return left.Any(a => right.Any(b => HostMatches(a, b)));
    }

    private static bool HostMatches(string left, string right)
        => left.Equals(right, StringComparison.OrdinalIgnoreCase)
           || IsWildcard(left) && DomainMatchesWildcard(left[2..], right)
           || IsWildcard(right) && DomainMatchesWildcard(right[2..], left);

    private static bool DomainMatchesWildcard(string suffix, string host)
        => host.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase);

    private static bool IsWildcard(string host) => host.StartsWith("*.", StringComparison.Ordinal);

    private static bool PathsOverlap(string left, string right)
    {
        var a = left.TrimEnd('/');
        var b = right.TrimEnd('/');

        if (a.Length == 0 || b.Length == 0)
        {
            return true;
        }

        return a == b
               || a.StartsWith(b + "/", StringComparison.Ordinal)
               || b.StartsWith(a + "/", StringComparison.Ordinal);
    }
}
