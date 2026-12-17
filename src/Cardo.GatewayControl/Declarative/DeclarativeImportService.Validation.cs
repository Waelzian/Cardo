using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Declarative;

public sealed partial class DeclarativeImportService
{
    private async Task ValidateAdoptPlans(
        GatewayDeployment deployment,
        List<AdoptPlan> plans,
        IReadOnlySet<string>? httpPlugins,
        IReadOnlySet<string>? streamPlugins,
        List<DeclarativeItemResult> items,
        CancellationToken cancellationToken)
    {
        var keys = await credentials.FindAsync(deployment.Id, cancellationToken);

        if (keys is null)
        {
            MarkAdoptInvalid(items, "credential_missing");
            return;
        }

        var connection = new ApisixConnection(
            await adminEndpoints.ResolveAsync(deployment, cancellationToken),
            keys.AdminKey,
            keys.ViewerKey);

        foreach (var plan in plans.Where(x => x.Action == "adopt"))
        {
            if (plan.Body["plugins"] is JsonObject plugins)
            {
                var (allowed, subsystem) = plan.Section == "services" || plan.Section == "plugin_configs"
                    ? (httpPlugins, "http")
                    : (streamPlugins, "stream");

                if (allowed is not null)
                {
                    var missing = plugins.Select(x => x.Key).Where(x => !allowed.Contains(x)).ToList();

                    if (missing.Count > 0)
                    {
                        SetItem(items, plan.Section, plan.ResourceId, "invalid",
                            $"plugin_not_loaded:{subsystem}:{string.Join(",", missing)}");
                        continue;
                    }
                }
            }

            try
            {
                var result = await plane.ValidateSchemaAsync(
                    connection,
                    plan.Section,
                    BuildProbeBody(plan),
                    cancellationToken);

                if (!result.Ok)
                {
                    SetItem(items, plan.Section, plan.ResourceId, "invalid",
                        $"invalid_schema:{result.Error}");
                }
            }
            catch (Exception ex) when (ex is ApisixException or HttpRequestException)
            {
                logger.LogWarning(ex, "声明式导入 schema 校验失败：{Kind}/{Id}", plan.Section, plan.ResourceId);
                SetItem(items, plan.Section, plan.ResourceId, "invalid", "schema_validation_failed");
            }
        }
    }

    private static JsonNode BuildProbeBody(AdoptPlan plan)
    {
        var body = (JsonObject)plan.Body.DeepClone();
        body["id"] ??= plan.ResourceId;
        return body;
    }

    private async Task<(IReadOnlySet<string>? Http, IReadOnlySet<string>? Stream)> LoadLivePluginsAsync(
        GatewayDeployment deployment,
        CancellationToken cancellationToken,
        List<string> warnings)
    {
        var keys = await credentials.FindAsync(deployment.Id, cancellationToken);

        if (keys is null)
        {
            warnings.Add("凭据缺失，跳过插件装载检查。");
            return (null, null);
        }

        var connection = new ApisixConnection(
            await adminEndpoints.ResolveAsync(deployment, cancellationToken),
            keys.AdminKey,
            keys.ViewerKey);

        try
        {
            var http = await plane.ListPluginsAsync(connection, cancellationToken);
            IReadOnlyList<string> stream = [];

            try
            {
                stream = await plane.ListPluginsAsync(connection, cancellationToken, "stream");
            }
            catch (ApisixException ex) when (ex.StatusCode is 400 or 404)
            {
                // stream 未启用。
            }

            return (http.ToHashSet(StringComparer.Ordinal), stream.ToHashSet(StringComparer.Ordinal));
        }
        catch (Exception ex) when (ex is ApisixException or HttpRequestException)
        {
            logger.LogWarning(ex, "声明式导入读取插件清单失败。");
            warnings.Add("无法读取 APISIX 插件清单，已跳过插件装载检查。");
            return (null, null);
        }
    }

    private async Task<Dictionary<string, string>> LoadManagedHashesAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
            .AsNoTracking()
            .Where(x => x.Id == deploymentId)
            .Select(x => new { x.AppliedReleaseId })
            .FirstAsync(cancellationToken);

        if (deployment.AppliedReleaseId is not { } releaseId)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var snapshotId = await db.GatewayReleases
            .Where(x => x.Id == releaseId)
            .Select(x => x.SnapshotId)
            .FirstOrDefaultAsync(cancellationToken);

        if (snapshotId is not { } id)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var resources = await db.SnapshotResources
            .AsNoTracking()
            .Where(x => x.SnapshotId == id)
            .Select(x => new { x.Kind, x.ResourceId, x.Body })
            .ToListAsync(cancellationToken);

        return resources.ToDictionary(
            x => $"{x.Kind}:{x.ResourceId}",
            x => ComparableHash(ParseBody(x.Body)),
            StringComparer.Ordinal);
    }
}
