using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class ReleaseService
{
    private async Task EnsureNoActiveReleaseAsync(Guid deploymentId, CancellationToken cancellationToken)
    {
        var active = await db.GatewayReleases.AnyAsync(
            x => x.DeploymentId == deploymentId
                 && (x.Status == ReleaseStatuses.Queued || x.Status == ReleaseStatuses.Applying),
            cancellationToken);

        if (active)
        {
            throw BusinessErrorException.Conflict(
                "release_in_progress",
                "该部署已有进行中的发布。");
        }
    }

    private async Task EnsureHasChangesAsync(
        Guid deploymentId,
        CompiledGateway compiled,
        CancellationToken cancellationToken)
    {
        // 编译 hash 含密钥指纹；密钥轮换而 body 仍是通用占位符时也能识别为变更。
        var targetHash = await (
                from deployment in db.GatewayDeployments
                join release in db.GatewayReleases on deployment.TargetReleaseId equals release.Id
                join snapshot in db.ConfigSnapshots on release.SnapshotId equals snapshot.Id
                where deployment.Id == deploymentId
                select snapshot.Hash)
            .FirstOrDefaultAsync(cancellationToken);

        if (targetHash is not null
            && !string.Equals(targetHash, compiled.Hash, StringComparison.Ordinal))
        {
            return;
        }

        var observed = await db.ObservedResources
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var desired = compiled.AllResources;

        if (observed.Count != desired.Count)
        {
            return;
        }

        var observedByKey = observed.ToDictionary(
            x => $"{x.Kind}:{x.ResourceId}",
            x => x,
            StringComparer.Ordinal);

        foreach (var resource in desired)
        {
            if (!observedByKey.TryGetValue($"{resource.Kind}:{resource.ResourceId}", out var current)
                || !MatchesObserved(resource.Body, current.Body))
            {
                return;
            }
        }

        throw BusinessErrorException.Conflict("no_changes", "当前草稿与运行时受管配置完全一致。");
    }

    private static bool MatchesObserved(JsonNode expected, string observedBody)
    {
        try
        {
            return JsonNode.Parse(observedBody) is { } observed
                   && ApisixVerification.MatchesManaged(expected, observed);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string SerializePolicies(IReadOnlyList<CompiledRoutePolicy> policies)
        => JsonSerializer.Serialize(policies.Select(x => new
        {
            routeId = x.RouteId,
            protection = x.Protection,
            resourceIdentifier = x.ResourceIdentifier,
            methodScopes = x.MethodScopes,
        }));
}
