using System.Text.Json;
using Cardo.ControlPanel.Contracts;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Services;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.ControlPanel.Services;

public sealed partial class GatewayExposeService
{
    private async Task<string> ResolveUpstreamHostAsync(
        ExposeToGatewayRequest request,
        GatewayDeployment deployment,
        CancellationToken cancellationToken)
    {
        switch (request.NetworkMode)
        {
            case "same-host":
                return "host.docker.internal";

            case "custom":
                return request.UpstreamHost!.Trim();

            case "lan":
            case "tunnel":
            case "public":
            {
                var serverId = request.ServerId
                               ?? throw BusinessErrorException.InvalidField(
                                   "server_required",
                                   "serverId",
                                   "按网络地址暴露时必须提供服务节点。");

                var server = await db.Servers
                                 .AsNoTracking()
                                 .FirstOrDefaultAsync(
                                     x => x.Id == serverId && x.DeletedAt == null,
                                     cancellationToken)
                             ?? throw BusinessErrorException.NotFound("服务器节点");

                var host = request.NetworkMode switch
                {
                    "lan" => server.PrivateIp,
                    "tunnel" => server.TunnelIp,
                    _ => server.PublicIp,
                };

                if (string.IsNullOrWhiteSpace(host))
                {
                    throw BusinessErrorException.InvalidField(
                        "network_address_missing",
                        "networkMode",
                        "节点没有配置对应的网络地址。");
                }

                return host.Trim();
            }

            default:
                throw BusinessErrorException.InvalidField(
                    "network_mode_invalid",
                    "networkMode",
                    "网络模式不合法。");
        }
    }

    private async Task<ApplicationResponse> EnsureApplicationAsync(
        ExposeToGatewayRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var name = request.ApplicationName.Trim();
        var existing = await applications.ListAsync(
            request.GatewayDeploymentId,
            new PageQuery(1, 100, name),
            cancellationToken);

        var application = existing.Items.FirstOrDefault(x => x.Name == name);
        if (application is null)
        {
            return await applications.CreateAsync(
                request.GatewayDeploymentId,
                new CreateApplicationRequest(
                    name,
                    $"由 {request.SourceType ?? "node"} 一键暴露创建",
                    request.ResourceIdentifier,
                    true),
                actor,
                cancellationToken);
        }

        if (!string.IsNullOrWhiteSpace(request.ResourceIdentifier)
            && application.ResourceIdentifier != request.ResourceIdentifier)
        {
            return await applications.UpdateAsync(
                application.Id,
                new UpdateApplicationRequest(
                    application.Name,
                    application.Description,
                    request.ResourceIdentifier,
                    application.Enabled,
                    application.Version ?? string.Empty),
                actor,
                cancellationToken);
        }

        return application;
    }

    private async Task TagSourceAsync(
        Guid routeId,
        string? sourceType,
        string? sourceId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(sourceType) || string.IsNullOrWhiteSpace(sourceId))
        {
            return;
        }

        await db.GatewayRoutes
            .Where(x => x.Id == routeId)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.SourceType, sourceType.Trim().ToLowerInvariant())
                    .SetProperty(x => x.SourceId, sourceId.Trim()),
                cancellationToken);
    }

    private async Task<(bool Published, Guid? ReleaseId, string? Warning)> TryPublishAsync(
        Guid deploymentId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        try
        {
            var release = await releases.CreateAsync(
                deploymentId,
                new CreateReleaseRequest("一键暴露自动发布"),
                actor,
                cancellationToken);
            return (true, release.Id, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "一键暴露后自动发布失败：{DeploymentId}", deploymentId);
            return (false, null, ex.GetBaseException().Message);
        }
    }
}
