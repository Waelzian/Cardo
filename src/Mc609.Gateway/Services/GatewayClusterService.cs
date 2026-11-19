using System.Text.Json;
using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.Gateway.Configuration;
using Mc609.Gateway.Models;
using Mc609.Platform;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Mc609.Gateway.Services;

/// <summary>上游集群与目标实例。删除/停用被引用或会掏空最后实例的操作返回 409。</summary>
public sealed class GatewayClusterService(
    Mc609DbContext db,
    GatewayConfigWriter writer,
    GatewayReferenceService references,
    AuditLogWriter audit,
    IClock clock)
{
    public async Task<IReadOnlyList<GatewayClusterSummary>> ListAsync(CancellationToken cancellationToken)
    {
        var clusters = await db.GatewayClusters
            .AsNoTracking()
            .Include(x => x.Destinations)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var counts = await db.GatewayRoutes
            .AsNoTracking()
            .GroupBy(x => x.ClusterId)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

        return clusters
            .Select(cluster => GatewayModelMapper.ToSummary(
                cluster,
                counts.TryGetValue(cluster.Id, out var count) ? count : 0))
            .ToList();
    }

    public async Task<GatewayClusterDetail> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var cluster = await db.GatewayClusters
                          .AsNoTracking()
                          .Include(x => x.Destinations)
                          .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("上游集群");

        var refs = await references.ListByClusterAsync(id, cancellationToken);
        return new GatewayClusterDetail(
            GatewayModelMapper.ToSummary(cluster, refs.Count),
            cluster.Description,
            GatewayYarpExtensionParser.ParseMetadataOnly(cluster.YarpJson, $"集群 {cluster.Name}"),
            cluster.Destinations.OrderBy(x => x.Name).Select(GatewayModelMapper.ToSummary).ToList(),
            refs);
    }

    public Task<GatewaySaveResult<GatewayClusterDetail>> CreateAsync(
        CreateGatewayClusterInput input,
        GatewayActor actor,
        CancellationToken cancellationToken)
    {
        var name = GatewayValidation.ValidateName(input.Name, "集群名称");
        var displayName = GatewayValidation.ValidateDisplayName(input.DisplayName, "显示名称");
        var description = GatewayValidation.ValidateDescription(input.Description);
        var yarpJson = BuildYarpJson(input.Metadata, name);

        return writer.SaveAsync(
            async token =>
            {
                if (await db.GatewayClusters.AnyAsync(x => x.Name == name, token))
                {
                    throw BusinessErrorException.Conflict("name_conflict", "集群名称已被使用。");
                }

                var now = clock.UtcNow;
                var cluster = new GatewayCluster
                {
                    Id = Guid.CreateVersion7(),
                    Name = name,
                    DisplayName = displayName,
                    Description = description,
                    Enabled = input.Enabled,
                    YarpJson = yarpJson,
                    CreatedAt = now,
                    UpdatedAt = now,
                };

                db.GatewayClusters.Add(cluster);
                await SaveWithNameConflictAsync(token);
                await WriteAuditAsync("gateway.cluster.created", actor, cluster.Id,
                    JsonSerializer.Serialize(new { cluster.Name, cluster.DisplayName }), token);

                return await GetAsync(cluster.Id, token);
            },
            actor.Id,
            cancellationToken);
    }

    public Task<GatewaySaveResult<GatewayClusterDetail>> UpdateAsync(
        Guid id,
        UpdateGatewayClusterInput input,
        GatewayActor actor,
        CancellationToken cancellationToken)
    {
        var name = GatewayValidation.ValidateName(input.Name, "集群名称");
        var displayName = GatewayValidation.ValidateDisplayName(input.DisplayName, "显示名称");
        var description = GatewayValidation.ValidateDescription(input.Description);
        var yarpJson = BuildYarpJson(input.Metadata, name);

        return writer.SaveAsync(
            async token =>
            {
                var cluster = await db.GatewayClusters.FirstOrDefaultAsync(x => x.Id == id, token)
                              ?? throw BusinessErrorException.NotFound("上游集群");

                if (await db.GatewayClusters.AnyAsync(x => x.Id != id && x.Name == name, token))
                {
                    throw BusinessErrorException.Conflict("name_conflict", "集群名称已被使用。");
                }

                var referenceCount = await references.CountByClusterAsync(id, token);
                if (!input.Enabled && cluster.Enabled && referenceCount > 0)
                {
                    throw BusinessErrorException.Conflict(
                        "cluster_in_use",
                        $"该集群仍被 {referenceCount} 条路由引用，请先迁移或停用这些路由。");
                }

                cluster.Name = name;
                cluster.DisplayName = displayName;
                cluster.Description = description;
                cluster.Enabled = input.Enabled;
                cluster.YarpJson = yarpJson;
                cluster.UpdatedAt = clock.UtcNow;

                await SaveWithNameConflictAsync(token);
                await WriteAuditAsync("gateway.cluster.updated", actor, cluster.Id,
                    JsonSerializer.Serialize(new { cluster.Name, cluster.Enabled, referenceCount }), token);

                return await GetAsync(cluster.Id, token);
            },
            actor.Id,
            cancellationToken);
    }

    public Task<GatewaySaveResult<GatewayDeleteResult>> DeleteAsync(
        Guid id,
        GatewayActor actor,
        CancellationToken cancellationToken)
        => writer.SaveAsync(
            async token =>
            {
                var cluster = await db.GatewayClusters.FirstOrDefaultAsync(x => x.Id == id, token)
                              ?? throw BusinessErrorException.NotFound("上游集群");

                var refs = await references.ListByClusterAsync(id, token);
                if (refs.Count > 0)
                {
                    var summary = string.Join("、", refs
                        .Take(5)
                        .Select(reference => $"{reference.ApplicationName}/{reference.RouteName}"));
                    throw BusinessErrorException.Conflict(
                        "cluster_in_use",
                        $"该集群仍被 {refs.Count} 条路由引用：{summary}。");
                }

                db.GatewayClusters.Remove(cluster);
                await SaveWithNameConflictAsync(token);
                await WriteAuditAsync("gateway.cluster.deleted", actor, id,
                    JsonSerializer.Serialize(new { cluster.Name }), token);

                return new GatewayDeleteResult(0);
            },
            actor.Id,
            cancellationToken);

    public Task<GatewaySaveResult<GatewayDestinationSummary>> CreateDestinationAsync(
        Guid clusterId,
        CreateGatewayDestinationInput input,
        GatewayActor actor,
        CancellationToken cancellationToken)
    {
        var name = GatewayValidation.ValidateName(input.Name, "目标实例名称");
        var address = GatewayValidation.ValidateAddress(input.Address);
        var host = ValidateHost(input.Host);
        var metadataJson = BuildDestinationMetadata(input.Metadata, name);

        return writer.SaveAsync(
            async token =>
            {
                var cluster = await db.GatewayClusters
                                  .Include(x => x.Destinations)
                                  .FirstOrDefaultAsync(x => x.Id == clusterId, token)
                              ?? throw BusinessErrorException.NotFound("上游集群");

                if (cluster.Destinations.Any(x => x.Name == name))
                {
                    throw BusinessErrorException.Conflict(
                        "name_conflict",
                        "同一集群内的目标实例名称必须唯一。");
                }

                var now = clock.UtcNow;
                var destination = new GatewayDestination
                {
                    Id = Guid.CreateVersion7(),
                    ClusterId = cluster.Id,
                    Name = name,
                    Address = address,
                    Host = host,
                    Enabled = input.Enabled,
                    MetadataJson = metadataJson,
                    CreatedAt = now,
                    UpdatedAt = now,
                };

                db.GatewayDestinations.Add(destination);
                cluster.UpdatedAt = now;
                await SaveWithNameConflictAsync(token);
                await WriteAuditAsync("gateway.destination.created", actor, destination.Id,
                    JsonSerializer.Serialize(new { destination.Name, destination.Address }), token);

                return GatewayModelMapper.ToSummary(destination);
            },
            actor.Id,
            cancellationToken);
    }

    public Task<GatewaySaveResult<GatewayDestinationSummary>> UpdateDestinationAsync(
        Guid id,
        UpdateGatewayDestinationInput input,
        GatewayActor actor,
        CancellationToken cancellationToken)
    {
        var name = GatewayValidation.ValidateName(input.Name, "目标实例名称");
        var address = GatewayValidation.ValidateAddress(input.Address);
        var host = ValidateHost(input.Host);
        var metadataJson = BuildDestinationMetadata(input.Metadata, name);

        return writer.SaveAsync(
            async token =>
            {
                var destination = await db.GatewayDestinations
                                      .Include(x => x.Cluster)
                                      .ThenInclude(x => x!.Destinations)
                                      .FirstOrDefaultAsync(x => x.Id == id, token)
                                  ?? throw BusinessErrorException.NotFound("目标实例");

                var cluster = destination.Cluster!;
                if (cluster.Destinations.Any(x => x.Id != id && x.Name == name))
                {
                    throw BusinessErrorException.Conflict(
                        "name_conflict",
                        "同一集群内的目标实例名称必须唯一。");
                }

                if (!input.Enabled && destination.Enabled)
                {
                    await EnsureNotLastDestinationAsync(destination, token);
                }

                destination.Name = name;
                destination.Address = address;
                destination.Host = host;
                destination.Enabled = input.Enabled;
                destination.MetadataJson = metadataJson;
                destination.UpdatedAt = clock.UtcNow;
                cluster.UpdatedAt = destination.UpdatedAt;

                await SaveWithNameConflictAsync(token);
                await WriteAuditAsync("gateway.destination.updated", actor, destination.Id,
                    JsonSerializer.Serialize(new { destination.Name, destination.Address, destination.Enabled }),
                    token);

                return GatewayModelMapper.ToSummary(destination);
            },
            actor.Id,
            cancellationToken);
    }

    public Task<GatewaySaveResult<GatewayDeleteResult>> DeleteDestinationAsync(
        Guid id,
        GatewayActor actor,
        CancellationToken cancellationToken)
        => writer.SaveAsync(
            async token =>
            {
                var destination = await db.GatewayDestinations
                                      .Include(x => x.Cluster)
                                      .ThenInclude(x => x!.Destinations)
                                      .FirstOrDefaultAsync(x => x.Id == id, token)
                                  ?? throw BusinessErrorException.NotFound("目标实例");

                if (destination.Enabled)
                {
                    await EnsureNotLastDestinationAsync(destination, token);
                }

                var cluster = destination.Cluster!;
                db.GatewayDestinations.Remove(destination);
                cluster.UpdatedAt = clock.UtcNow;
                await SaveWithNameConflictAsync(token);
                await WriteAuditAsync("gateway.destination.deleted", actor, id,
                    JsonSerializer.Serialize(new { destination.Name, destination.Address }), token);

                return new GatewayDeleteResult(0);
            },
            actor.Id,
            cancellationToken);

    private async Task EnsureNotLastDestinationAsync(
        GatewayDestination destination,
        CancellationToken cancellationToken)
    {
        var otherEnabled = await db.GatewayDestinations.CountAsync(
            x => x.ClusterId == destination.ClusterId && x.Id != destination.Id && x.Enabled,
            cancellationToken);

        if (otherEnabled > 0)
        {
            return;
        }

        var referenced = await references.CountByClusterAsync(destination.ClusterId, cancellationToken);
        if (referenced > 0)
        {
            throw BusinessErrorException.Conflict(
                "last_destination",
                $"该集群被 {referenced} 条路由引用，不能移除最后一个启用中的目标实例。");
        }
    }

    private static string? ValidateHost(string? value)
    {
        var host = value?.Trim();
        if (string.IsNullOrEmpty(host))
        {
            return null;
        }

        return host.Length > 253 || host.Contains('/') || host.Contains(' ')
            ? throw BusinessErrorException.Invalid(
                "gateway_validation_failed",
                "目标实例的 Host 格式不正确。")
            : host;
    }

    private static string BuildYarpJson(IReadOnlyDictionary<string, string>? metadata, string name)
    {
        var json = GatewayModelMapper.BuildYarpJson(metadata);
        GatewayYarpExtensionParser.ParseMetadataOnly(json, $"集群 {name}");
        return json;
    }

    private static string BuildDestinationMetadata(IReadOnlyDictionary<string, string>? metadata, string name)
    {
        var json = GatewayModelMapper.BuildMetadataJson(metadata);
        GatewayYarpExtensionParser.ParseDestinationMetadata(json, $"目标实例 {name}");
        return json;
    }

    private async Task SaveWithNameConflictAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("name_conflict", "名称已被使用。");
        }
        catch (DbUpdateConcurrencyException)
        {
            throw BusinessErrorException.Conflict(
                "concurrency_conflict",
                "该对象已被他人修改，请刷新后重试。");
        }
    }

    private Task WriteAuditAsync(
        string action,
        GatewayActor actor,
        Guid targetId,
        string detail,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_cluster",
            targetId.ToString(),
            detail,
            actor.Ip,
            cancellationToken);
}
