using System.Text.Json;
using Cardo.Data;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using static Cardo.ServerControl.Services.ServerFileSupport;

namespace Cardo.ServerControl.Services;

public sealed partial class ServerContainerWorkspaceService
{
    public async Task<IReadOnlyList<ServerVolumeSummary>> ListVolumesAsync(
        Guid serverId,
        CancellationToken cancellationToken)
        => await ExecuteAsync<IReadOnlyList<ServerVolumeSummary>>(
            serverId,
            "volume.list",
            string.Empty,
            null,
            cancellationToken) ?? [];

    public Task<ServerContainerOperationResult> CreateVolumeAsync(
        Guid serverId,
        CreateServerVolumeRequest request,
        CancellationToken cancellationToken)
    {
        var name = RequireTarget(request.Name, 128);
        return ExecuteOperationAsync(
            serverId,
            "volume.create",
            name,
            new { name, driver = request.Driver },
            cancellationToken);
    }

    public Task<ServerContainerOperationResult> RemoveVolumeAsync(
        Guid serverId,
        string name,
        CancellationToken cancellationToken)
        => ExecuteOperationAsync(
            serverId,
            "volume.remove",
            RequireTarget(name, 128),
            null,
            cancellationToken);

    public Task<ServerContainerOperationResult> PruneVolumesAsync(
        Guid serverId,
        CancellationToken cancellationToken)
        => ExecuteOperationAsync(serverId, "volume.prune", string.Empty, null, cancellationToken);

    public async Task<IReadOnlyList<ServerNetworkSummary>> ListNetworksAsync(
        Guid serverId,
        CancellationToken cancellationToken)
        => await ExecuteAsync<IReadOnlyList<ServerNetworkSummary>>(
            serverId,
            "network.list",
            string.Empty,
            null,
            cancellationToken) ?? [];

    public Task<ServerContainerOperationResult> CreateNetworkAsync(
        Guid serverId,
        CreateServerNetworkRequest request,
        CancellationToken cancellationToken)
    {
        var name = RequireTarget(request.Name, 128);
        return ExecuteOperationAsync(
            serverId,
            "network.create",
            name,
            new
            {
                name,
                driver = request.Driver,
                subnet = request.Subnet,
                gateway = request.Gateway,
                @internal = request.Internal,
            },
            cancellationToken);
    }

    public Task<ServerContainerOperationResult> AttachNetworkAsync(
        Guid serverId,
        string network,
        string containerId,
        bool detach,
        CancellationToken cancellationToken)
        => ExecuteOperationAsync(
            serverId,
            detach ? "network.detach" : "network.attach",
            RequireTarget(network, 128),
            new { containerId = RequireTarget(containerId, 128) },
            cancellationToken);

    public Task<ServerContainerOperationResult> RemoveNetworkAsync(
        Guid serverId,
        string name,
        CancellationToken cancellationToken)
        => ExecuteOperationAsync(
            serverId,
            "network.remove",
            RequireTarget(name, 128),
            null,
            cancellationToken);

    public Task<ServerContainerOperationResult> PruneNetworksAsync(
        Guid serverId,
        CancellationToken cancellationToken)
        => ExecuteOperationAsync(serverId, "network.prune", string.Empty, null, cancellationToken);
}
