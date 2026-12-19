using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 只读资源浏览器：展示 observed_resources（含外部资源）与受管集合，
/// 观测与期望 body 均已脱敏；不提供任何写操作。刷新走显式端点并只写观测表。
/// </summary>
public sealed class GatewayResourceBrowserService(
    CardoDbContext db,
    DeploymentCredentialStore credentials,
    IGatewayAdminEndpointSelector adminEndpoints,
    PluginPolicyService pluginPolicies,
    ApisixObservedReader observedReader,
    DriftService drift,
    IClock clock)
{
    public async Task<GatewayResourceListResponse> ListAsync(
        Guid deploymentId,
        string? kind,
        bool? managed,
        string? search,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        await EnsureDeploymentAsync(deploymentId, cancellationToken);

        var managedKeys = await LoadManagedKeysAsync(deploymentId, cancellationToken);
        var source = db.ObservedResources
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId);

        if (!string.IsNullOrWhiteSpace(kind))
        {
            source = source.Where(x => x.Kind == kind);
        }

        if (!string.IsNullOrWhiteSpace(query.NormalizedSearch))
        {
            var term = query.NormalizedSearch;
            source = source.Where(x => EF.Functions.ILike(x.ResourceId, $"%{term}%"));
        }

        var total = await source.CountAsync(cancellationToken);
        var rows = await source
            .OrderBy(x => x.Kind)
            .ThenBy(x => x.ResourceId)
            .Skip((query.NormalizedPage - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(row =>
        {
            var isManaged = managedKeys.Contains(ApisixObservedReader.Key(row.Kind, row.ResourceId));
            return new GatewayObservedResourceItem(
                row.Kind,
                row.ResourceId,
                isManaged,
                isManaged ? "managed" : "external",
                ReadName(row.Body),
                row.Hash,
                row.ModifiedIndex,
                row.ObservedAt);
        });

        if (managed is not null)
        {
            items = items.Where(x => x.Managed == managed.Value);
        }

        return new GatewayResourceListResponse(
            items.ToList(),
            total,
            rows.Count == 0 ? null : rows.Max(x => x.ObservedAt));
    }

    public async Task<GatewayResourceDetailResponse> GetAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        CancellationToken cancellationToken)
    {
        await EnsureDeploymentAsync(deploymentId, cancellationToken);

        var row = await db.ObservedResources
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.DeploymentId == deploymentId
                     && x.Kind == kind
                     && x.ResourceId == resourceId,
                cancellationToken);

        var expected = await LoadExpectedAsync(deploymentId, kind, resourceId, cancellationToken);
        if (row is null && expected is null)
        {
            throw BusinessErrorException.NotFound("观测资源");
        }

        var managed = expected is not null;

        return new GatewayResourceDetailResponse(
            row?.Kind ?? kind,
            row?.ResourceId ?? resourceId,
            managed,
            row is null ? null : JsonNode.Parse(row.Body) ?? new JsonObject(),
            expected,
            row?.ModifiedIndex,
            row?.ObservedAt);
    }

    public async Task<ResourceRefreshResponse> RefreshAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await EnsureDeploymentAsync(deploymentId, cancellationToken);
        var keys = await credentials.FindAsync(deploymentId, cancellationToken)
                   ?? throw BusinessErrorException.Conflict("credential_missing", "该部署缺少可用凭据。");

        var connection = new ApisixConnection(
            await adminEndpoints.ResolveAsync(deployment, cancellationToken),
            keys.AdminKey,
            keys.ViewerKey);
        var schemas = await pluginPolicies.GetSchemaSetAsync(deploymentId, cancellationToken);
        var observed = await observedReader.ReadAsync(connection, deploymentId, schemas, cancellationToken);

        await drift.PersistObservedAsync(deploymentId, observed, cancellationToken);

        return new ResourceRefreshResponse(observed.Count, clock.UtcNow);
    }

    private async Task<GatewayDeployment> EnsureDeploymentAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
        => await db.GatewayDeployments
               .AsNoTracking()
               .FirstOrDefaultAsync(x => x.Id == deploymentId && x.DeletedAt == null, cancellationToken)
           ?? throw BusinessErrorException.NotFound("网关部署");

    private async Task<HashSet<string>> LoadManagedKeysAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var resourceKeys = await (
                from deployment in db.GatewayDeployments
                join release in db.GatewayReleases on deployment.AppliedReleaseId equals release.Id
                join resource in db.SnapshotResources on release.SnapshotId equals resource.SnapshotId
                where deployment.Id == deploymentId
                select new { resource.Kind, resource.ResourceId })
            .ToListAsync(cancellationToken);

        return resourceKeys
            .Select(x => ApisixObservedReader.Key(x.Kind, x.ResourceId))
            .ToHashSet(StringComparer.Ordinal);
    }

    private async Task<JsonNode?> LoadExpectedAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        CancellationToken cancellationToken)
    {
        var body = await (
                from deployment in db.GatewayDeployments
                join release in db.GatewayReleases on deployment.AppliedReleaseId equals release.Id
                join resource in db.SnapshotResources on release.SnapshotId equals resource.SnapshotId
                where deployment.Id == deploymentId
                      && resource.Kind == kind
                      && resource.ResourceId == resourceId
                select resource.Body)
            .FirstOrDefaultAsync(cancellationToken);

        if (body is null)
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ReadName(string body)
    {
        try
        {
            if (JsonNode.Parse(body) is not JsonObject obj)
            {
                return null;
            }

            foreach (var key in new[] { "name", "desc", "username", "id" })
            {
                if (obj[key]?.GetValue<string>() is { Length: > 0 } value)
                {
                    return value;
                }
            }
        }
        catch (JsonException)
        {
            // 损坏 body 由漂移/对账报告。
        }

        return null;
    }
}
