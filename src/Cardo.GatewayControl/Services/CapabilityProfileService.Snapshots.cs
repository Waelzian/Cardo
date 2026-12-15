using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class CapabilityProfileService
{
    /// <summary>从已发布快照收集实际引用的插件名，用于判断升级后是否缺少插件。</summary>
    private async Task<(HashSet<string> Http, HashSet<string> Stream)> LoadReferencedPluginsAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var http = new HashSet<string>(StringComparer.Ordinal);
        var stream = new HashSet<string>(StringComparer.Ordinal);

        var deployment = await db.GatewayDeployments
            .AsNoTracking()
            .Where(x => x.Id == deploymentId)
            .Select(x => new { x.AppliedReleaseId })
            .FirstOrDefaultAsync(cancellationToken);

        if (deployment?.AppliedReleaseId is not { } releaseId)
        {
            return (http, stream);
        }

        var snapshotId = await db.GatewayReleases
            .Where(x => x.Id == releaseId)
            .Select(x => x.SnapshotId)
            .FirstOrDefaultAsync(cancellationToken);

        if (snapshotId is not { } id)
        {
            return (http, stream);
        }

        var resources = await db.SnapshotResources
            .AsNoTracking()
            .Where(x => x.SnapshotId == id)
            .Select(x => new { x.Kind, x.Body })
            .ToListAsync(cancellationToken);

        foreach (var resource in resources)
        {
            try
            {
                if (JsonNode.Parse(resource.Body) is not JsonObject body
                    || body["plugins"] is not JsonObject plugins)
                {
                    continue;
                }

                var target = resource.Kind == SnapshotResourceKinds.StreamRoute ? stream : http;

                foreach (var pair in plugins)
                {
                    target.Add(pair.Key);
                }
            }
            catch (JsonException)
            {
                // 快照损坏由编译/对账报告，这里跳过。
            }
        }

        return (http, stream);
    }

    private static List<string> ParseStrings(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return (JsonNode.Parse(json) as JsonArray ?? [])
                .Select(x => x?.GetValue<string>())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Cast<string>()
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
