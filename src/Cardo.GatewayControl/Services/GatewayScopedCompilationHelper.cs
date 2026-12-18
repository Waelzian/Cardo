using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Security;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 分区编译与回滚合并：将目标环境的草稿/历史切片与物理网关当前已生效的其他环境切片安全合并，
/// 确保环境发布与回滚互不覆盖、且在发布前完成跨环境冲突拦截。
/// </summary>
internal static class GatewayScopedCompilationHelper
{
    public static async Task<CompiledGateway> MergeWithAppliedAsync(
        CardoDbContext db,
        GatewaySecretProtector protector,
        Guid? appliedReleaseId,
        Guid targetEnvironmentId,
        bool includeGlobal,
        CompiledGateway envCompiled,
        CancellationToken cancellationToken)
    {
        if (appliedReleaseId is not { } releaseId)
        {
            return envCompiled;
        }

        var snapshotId = await db.GatewayReleases
            .AsNoTracking()
            .Where(x => x.Id == releaseId)
            .Select(x => x.SnapshotId)
            .FirstOrDefaultAsync(cancellationToken);

        if (snapshotId is not { } id)
        {
            return envCompiled;
        }

        var snapshot = await db.ConfigSnapshots
            .AsNoTracking()
            .Include(x => x.Resources)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        if (snapshot is null)
        {
            return envCompiled;
        }

        var secretMap = await GatewayScopedSnapshotReader.LoadSecretsAsync(db, protector, id, cancellationToken);
        var preserved = GatewayScopedSnapshotReader.SelectResources(
            snapshot.Resources,
            secretMap,
            keepTargetEnv: false,
            targetEnvironmentId,
            keepGlobal: !includeGlobal);

        if (preserved.Count == 0)
        {
            return envCompiled;
        }

        var blocking = new List<CompileIssue>(envCompiled.Blocking);
        DetectCrossSliceConflicts(envCompiled.Resources, preserved, blocking);

        var mergedResources = envCompiled.Resources
            .Concat(preserved)
            .OrderBy(x => SnapshotResourceKinds.Order(x.Kind))
            .ThenBy(x => x.Kind, StringComparer.Ordinal)
            .ThenBy(x => x.ResourceId, StringComparer.Ordinal)
            .ToList();

        var mergedPolicies = GatewayScopedSnapshotReader.MergePolicies(snapshot.RoutePolicies, envCompiled.Policies, preserved);
        var mergedBaseline = GatewayScopedBaselineMerger.Merge(
            snapshot.Baseline,
            envCompiled.Baseline,
            targetEnvironmentId,
            includeGlobal);

        return new CompiledGateway(
            mergedResources,
            mergedPolicies,
            mergedBaseline,
            GatewayCompiler.ComputeHash(mergedResources),
            blocking,
            envCompiled.Warnings);
    }

    public static async Task<CompiledGateway> BuildRollbackAsync(
        CardoDbContext db,
        GatewaySecretProtector protector,
        Guid targetSnapshotId,
        Guid? appliedSnapshotId,
        Guid targetEnvironmentId,
        bool includeGlobal,
        CancellationToken cancellationToken)
    {
        var targetSnapshot = await db.ConfigSnapshots
            .AsNoTracking()
            .Include(x => x.Resources)
            .FirstOrDefaultAsync(x => x.Id == targetSnapshotId, cancellationToken)
            ?? throw BusinessErrorException.NotFound("目标快照");

        var targetSecrets = await GatewayScopedSnapshotReader.LoadSecretsAsync(db, protector, targetSnapshotId, cancellationToken);
        var targetSlice = GatewayScopedSnapshotReader.SelectResources(
            targetSnapshot.Resources,
            targetSecrets,
            keepTargetEnv: true,
            targetEnvironmentId,
            keepGlobal: includeGlobal);

        var preserved = new List<CompiledResource>();
        ConfigSnapshot? appliedSnapshot = null;

        if (appliedSnapshotId is { } appliedId && appliedId != targetSnapshotId)
        {
            appliedSnapshot = await db.ConfigSnapshots
                .AsNoTracking()
                .Include(x => x.Resources)
                .FirstOrDefaultAsync(x => x.Id == appliedId, cancellationToken);

            if (appliedSnapshot is not null)
            {
                var appliedSecrets = await GatewayScopedSnapshotReader.LoadSecretsAsync(db, protector, appliedId, cancellationToken);
                preserved = GatewayScopedSnapshotReader.SelectResources(
                    appliedSnapshot.Resources,
                    appliedSecrets,
                    keepTargetEnv: false,
                    targetEnvironmentId,
                    keepGlobal: !includeGlobal);
            }
        }

        var blocking = new List<CompileIssue>();
        DetectCrossSliceConflicts(targetSlice, preserved, blocking);
        if (blocking.Count > 0)
        {
            throw BusinessErrorException.Conflict("rollback_conflict", blocking[0].Message);
        }

        var mergedResources = targetSlice
            .Concat(preserved)
            .OrderBy(x => SnapshotResourceKinds.Order(x.Kind))
            .ThenBy(x => x.Kind, StringComparer.Ordinal)
            .ThenBy(x => x.ResourceId, StringComparer.Ordinal)
            .ToList();

        var targetPolicies = GatewayScopedSnapshotReader.ParsePolicies(targetSnapshot.RoutePolicies)
            .Where(p => targetSlice.Any(r => r.Kind == SnapshotResourceKinds.Route && r.ResourceId == p.RouteId))
            .ToList();
        var mergedPolicies = GatewayScopedSnapshotReader.MergePolicies(appliedSnapshot?.RoutePolicies, targetPolicies, preserved);
        var mergedBaseline = GatewayScopedBaselineMerger.Merge(
            appliedSnapshot?.Baseline,
            targetSnapshot.Baseline,
            targetEnvironmentId,
            includeGlobal);

        return new CompiledGateway(
            mergedResources,
            mergedPolicies,
            mergedBaseline,
            GatewayCompiler.ComputeHash(mergedResources),
            [],
            []);
    }

    private static void DetectCrossSliceConflicts(
        IReadOnlyList<CompiledResource> currentSlice,
        IReadOnlyList<CompiledResource> otherSlice,
        List<CompileIssue> blocking)
    {
        if (otherSlice.Count == 0)
        {
            return;
        }

        var otherRoutes = otherSlice.Where(x => x.Kind == SnapshotResourceKinds.Route).ToList();
        foreach (var route in currentSlice.Where(x => x.Kind == SnapshotResourceKinds.Route))
        {
            if (otherRoutes.Any(other => RoutesOverlapExactly(route.Body, other.Body)))
            {
                blocking.Add(new CompileIssue(
                    "route_conflict",
                    "与当前物理网关上其他环境的已发布路由存在冲突。",
                    SnapshotResourceKinds.Route,
                    route.ResourceId,
                    route.Body["name"]?.GetValue<string>()));
            }
        }

        var otherSsls = otherSlice.Where(x => x.Kind == SnapshotResourceKinds.Ssl).ToList();
        foreach (var ssl in currentSlice.Where(x => x.Kind == SnapshotResourceKinds.Ssl))
        {
            var snis = ReadStrings(ssl.Body["snis"]);
            if (otherSsls.Any(other => ReadStrings(other.Body["snis"])
                    .Any(existing => snis.Any(s => CertificateCoverage.Intersects(existing, s)))))
            {
                blocking.Add(new CompileIssue(
                    "sni_conflict",
                    "SNI 与当前物理网关上其他环境的已发布证书存在冲突。",
                    SnapshotResourceKinds.Ssl,
                    ssl.ResourceId,
                    ssl.Body["desc"]?.GetValue<string>()));
            }
        }
    }

    private static bool RoutesOverlapExactly(JsonObject left, JsonObject right)
        => ReadStrings(left["uris"]).SetEquals(ReadStrings(right["uris"]))
           && ReadStrings(left["hosts"]).SetEquals(ReadStrings(right["hosts"]))
           && ReadStrings(left["methods"]).SetEquals(ReadStrings(right["methods"]));

    private static HashSet<string> ReadStrings(JsonNode? node)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (node is not JsonArray arr)
        {
            return set;
        }

        foreach (var item in arr)
        {
            if (item?.GetValue<string>() is { Length: > 0 } value)
            {
                set.Add(value);
            }
        }

        return set;
    }
}
