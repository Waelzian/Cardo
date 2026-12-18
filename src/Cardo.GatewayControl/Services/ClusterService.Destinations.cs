using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class ClusterService
{
    public async Task<IReadOnlyList<DestinationResponse>> ListDestinationsAsync(
        Guid clusterId,
        CancellationToken cancellationToken)
    {
        var cluster = await FindAsync(clusterId, cancellationToken);
        return cluster.Destinations
            .OrderBy(x => x.Host)
            .ThenBy(x => x.Port)
            .Select(x => ToResponse(db, x))
            .ToList();
    }

    public async Task<DestinationResponse> CreateDestinationAsync(
        Guid clusterId,
        CreateDestinationRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var cluster = await FindAsync(clusterId, cancellationToken);
        var (host, port, weight) = ValidateDestination(request.Host, request.Port, request.Weight);
        await EnsureDestinationAvailableAsync(clusterId, null, host, port, cancellationToken);

        var now = clock.UtcNow;
        var destination = new GatewayDestination
        {
            Id = Guid.CreateVersion7(),
            EnvironmentId = cluster.EnvironmentId,
            ClusterId = clusterId,
            Host = host,
            Port = port,
            Weight = weight,
            Enabled = request.Enabled,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.GatewayDestinations.Add(destination);
        cluster.UpdatedAt = now;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_destination", "该集群已存在相同地址与端口的目标。");
        }

        await WriteAuditAsync("gateway.destination.created", destination.Id, actor, cancellationToken);
        await db.Entry(destination).ReloadAsync(cancellationToken);
        return ToResponse(db, destination);
    }

    public async Task<DestinationResponse> UpdateDestinationAsync(
        Guid destinationId,
        UpdateDestinationRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var destination = await db.GatewayDestinations
                              .FirstOrDefaultAsync(
                                  x => x.Id == destinationId && x.EnvironmentId == envContext.EnvironmentId,
                                  cancellationToken)
                          ?? throw BusinessErrorException.NotFound("上游目标");

        var (host, port, weight) = ValidateDestination(request.Host, request.Port, request.Weight);
        await EnsureDestinationAvailableAsync(
            destination.ClusterId,
            destinationId,
            host,
            port,
            cancellationToken);

        RowVersion.Apply(db, destination, request.Version);
        destination.Host = host;
        destination.Port = port;
        destination.Weight = weight;
        destination.Enabled = request.Enabled;
        destination.UpdatedAt = clock.UtcNow;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw RowVersion.Conflict();
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_destination", "该集群已存在相同地址与端口的目标。");
        }

        await WriteAuditAsync("gateway.destination.updated", destination.Id, actor, cancellationToken);
        return ToResponse(db, destination);
    }

    public async Task DeleteDestinationAsync(
        Guid destinationId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var destination = await db.GatewayDestinations
                              .FirstOrDefaultAsync(
                                  x => x.Id == destinationId && x.EnvironmentId == envContext.EnvironmentId,
                                  cancellationToken)
                          ?? throw BusinessErrorException.NotFound("上游目标");

        var clusterId = await db.GatewayUpstreamClusters
            .Where(x => x.Id == destination.ClusterId)
            .Select(x => (Guid?)x.DeploymentId)
            .FirstOrDefaultAsync(cancellationToken)
                        ?? throw BusinessErrorException.NotFound("上游集群");
        await deployments.FindAsync(clusterId, cancellationToken);

        db.GatewayDestinations.Remove(destination);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.destination.deleted", destinationId, actor, cancellationToken);
    }
}
