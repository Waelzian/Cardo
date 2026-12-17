using Cardo.Platform.Security;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Services;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;

namespace Cardo.ServerControl.Endpoints;

/// <summary>容器工作台：容器/镜像/卷/网络/Compose Stack 的查询与受控动作。</summary>
public static class ServerContainerEndpoints
{
    private static readonly string Read = PermissionPolicies.For(CardoPermissions.ServersRead);
    private static readonly string Operate = PermissionPolicies.For(CardoPermissions.ServersOperate);

    public static void MapServerContainerEndpoints(this IEndpointRouteBuilder app)
    {
        var servers = app.MapGroup("/api/servers")
            .AddEndpointFilter<ServerContainerAuditFilter>();

        servers.MapGet("/{id:guid}/containers", ListContainersAsync).RequireAuthorization(Read);
        servers.MapGet("/{id:guid}/containers/{containerId}", InspectAsync).RequireAuthorization(Read);
        servers.MapGet("/{id:guid}/containers/{containerId}/stats", StatsAsync).RequireAuthorization(Read);
        servers.MapPost("/{id:guid}/containers/{containerId}/actions/{action}", ContainerActionAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa)
            .RequireRateLimiting(ServerRateLimitPolicies.CommandCreate);

        servers.MapGet("/{id:guid}/images", ListImagesAsync).RequireAuthorization(Read);
        servers.MapPost("/{id:guid}/images/pull", PullImageAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa)
            .RequireRateLimiting(ServerRateLimitPolicies.CommandCreate);
        servers.MapPost("/{id:guid}/images/tag", TagImageAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapPost("/{id:guid}/images/prune", PruneImagesAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapDelete("/{id:guid}/images", RemoveImageAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        servers.MapGet("/{id:guid}/volumes", ListVolumesAsync).RequireAuthorization(Read);
        servers.MapPost("/{id:guid}/volumes", CreateVolumeAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapPost("/{id:guid}/volumes/prune", PruneVolumesAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapDelete("/{id:guid}/volumes/{name}", RemoveVolumeAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        servers.MapGet("/{id:guid}/networks", ListNetworksAsync).RequireAuthorization(Read);
        servers.MapPost("/{id:guid}/networks", CreateNetworkAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapPost("/{id:guid}/networks/prune", PruneNetworksAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapPost("/{id:guid}/networks/{name}/members", AttachNetworkAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
        servers.MapDelete("/{id:guid}/networks/{name}", RemoveNetworkAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);

        servers.MapGet("/{id:guid}/stacks", ListStacksAsync).RequireAuthorization(Read);
        servers.MapPost("/{id:guid}/stacks/validate", ValidateStackAsync).RequireAuthorization(Read);
        servers.MapPut("/{id:guid}/stacks/{name}", DeployStackAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa)
            .RequireRateLimiting(ServerRateLimitPolicies.CommandCreate);
        servers.MapPost("/{id:guid}/stacks/{name}/actions/{action}", StackActionAsync)
            .RequireAuthorization(Operate)
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ListContainersAsync(
        Guid id,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.ListContainersAsync(id, cancellationToken));

    private static async Task<IResult> InspectAsync(
        Guid id,
        string containerId,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.InspectAsync(id, containerId, cancellationToken));

    private static async Task<IResult> StatsAsync(
        Guid id,
        string containerId,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.StatsAsync(id, containerId, cancellationToken));

    private static async Task<IResult> ContainerActionAsync(
        Guid id,
        string containerId,
        string action,
        RemoveServerContainerRequest? request,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.ContainerActionAsync(
            id,
            containerId,
            action,
            action == "remove" ? request ?? new RemoveServerContainerRequest() : null,
            cancellationToken));

    private static async Task<IResult> ListImagesAsync(
        Guid id,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.ListImagesAsync(id, cancellationToken));

    private static async Task<IResult> PullImageAsync(
        Guid id,
        PullServerImageRequest request,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.PullImageAsync(id, request, cancellationToken));

    private static async Task<IResult> TagImageAsync(
        Guid id,
        TagServerImageRequest request,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.TagImageAsync(id, request, cancellationToken));

    private static async Task<IResult> RemoveImageAsync(
        Guid id,
        string reference,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.RemoveImageAsync(id, reference, cancellationToken));

    private static async Task<IResult> PruneImagesAsync(
        Guid id,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.PruneImagesAsync(id, cancellationToken));

    private static async Task<IResult> ListVolumesAsync(
        Guid id,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.ListVolumesAsync(id, cancellationToken));

    private static async Task<IResult> CreateVolumeAsync(
        Guid id,
        CreateServerVolumeRequest request,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.CreateVolumeAsync(id, request, cancellationToken));

    private static async Task<IResult> RemoveVolumeAsync(
        Guid id,
        string name,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.RemoveVolumeAsync(id, name, cancellationToken));

    private static async Task<IResult> PruneVolumesAsync(
        Guid id,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.PruneVolumesAsync(id, cancellationToken));

    private static async Task<IResult> ListNetworksAsync(
        Guid id,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.ListNetworksAsync(id, cancellationToken));

    private static async Task<IResult> CreateNetworkAsync(
        Guid id,
        CreateServerNetworkRequest request,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.CreateNetworkAsync(id, request, cancellationToken));

    private static async Task<IResult> AttachNetworkAsync(
        Guid id,
        string name,
        AttachServerNetworkRequest request,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.AttachNetworkAsync(
            id,
            name,
            request.ContainerId,
            detach: false,
            cancellationToken));

    private static async Task<IResult> RemoveNetworkAsync(
        Guid id,
        string name,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.RemoveNetworkAsync(id, name, cancellationToken));

    private static async Task<IResult> PruneNetworksAsync(
        Guid id,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.PruneNetworksAsync(id, cancellationToken));

    private static async Task<IResult> ListStacksAsync(
        Guid id,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.ListStacksAsync(id, cancellationToken));

    private static async Task<IResult> ValidateStackAsync(
        Guid id,
        DeployServerStackRequest request,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.ValidateStackAsync(id, request, cancellationToken));

    private static async Task<IResult> DeployStackAsync(
        Guid id,
        string name,
        DeployServerStackRequest request,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.DeployStackAsync(id, name, request, cancellationToken));

    private static async Task<IResult> StackActionAsync(
        Guid id,
        string name,
        string action,
        DeployServerStackRequest? request,
        ServerContainerWorkspaceService workspace,
        CancellationToken cancellationToken)
        => Results.Ok(await workspace.StackActionAsync(
            id,
            name,
            action,
            request?.PurgeVolumes ?? false,
            cancellationToken));
}
