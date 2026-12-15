using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class DeploymentService
{
    private static (string? RegionLabel, double? Longitude, double? Latitude) NormalizeMapCoordinates(
        string? regionLabel,
        double? longitude,
        double? latitude)
    {
        var label = GatewayValidation.OptionalText(regionLabel, 100, "区域标签");

        if (longitude is null != latitude is null)
        {
            throw BusinessErrorException.Invalid(
                "invalid_coordinates",
                "经度和纬度必须同时填写或同时留空。");
        }

        if (longitude is < -180 or > 180)
        {
            throw BusinessErrorException.Invalid("invalid_coordinates", "经度必须在 -180 到 180 之间。");
        }

        if (latitude is < -90 or > 90)
        {
            throw BusinessErrorException.Invalid("invalid_coordinates", "纬度必须在 -90 到 90 之间。");
        }

        return (label, longitude, latitude);
    }

    /// <summary>校验宿主节点存在且未删除；空值原样返回。</summary>
    private async Task<Guid?> RequireHostNodeAsync(
        Guid? hostNodeId,
        CancellationToken cancellationToken)
    {
        if (hostNodeId is null)
        {
            return null;
        }

        var exists = await db.Servers.AnyAsync(
            x => x.Id == hostNodeId && x.DeletedAt == null,
            cancellationToken);

        if (!exists)
        {
            throw BusinessErrorException.NotFound("服务器节点");
        }

        return hostNodeId;
    }

    private async Task EnsureNameAvailableAsync(
        Guid? excludeId,
        string name,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayDeployments.AnyAsync(
            x => x.DeletedAt == null
                 && x.Name == name
                 && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("duplicate_deployment", "已存在同名部署。");
        }
    }

    private async Task EnsureAdminUrlChangeAllowedAsync(
        GatewayDeployment deployment,
        string adminUrl,
        CancellationToken cancellationToken)
    {
        if (string.Equals(deployment.AdminUrl, adminUrl, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // 有发布历史或已收敛状态的部署换 Admin URL 会在旧 APISIX 留下永久残留；
        // 必须先下线或改为新建部署。
        var hasHistory = deployment.AppliedReleaseId is not null
                         || await db.GatewayReleases.AnyAsync(
                             x => x.DeploymentId == deployment.Id,
                             cancellationToken)
                         || await db.ObservedResources.AnyAsync(
                             x => x.DeploymentId == deployment.Id,
                             cancellationToken);

        if (hasHistory)
        {
            throw BusinessErrorException.Conflict(
                "admin_url_locked",
                "该部署已有发布或观测记录，不能直接修改 Admin URL；请先下线，或新建部署。");
        }
    }

    private async Task EnsureAdminUrlAvailableAsync(
        Guid? excludeId,
        string adminUrl,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayDeployments.AnyAsync(
            x => x.AdminUrl == adminUrl
                 && x.DeletedAt == null
                 && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("duplicate_admin_url", "该 Admin URL 已被其他部署使用。");
        }

        if (!TryParseHttpEndpoint(adminUrl, out var endpoint))
        {
            return;
        }

        var endpointExists = await db.GatewayEndpoints.AnyAsync(
            x => x.Role == GatewayEndpointRoles.Admin
                 && x.DeletedAt == null
                 && x.Scheme == endpoint.Scheme
                 && x.Host == endpoint.Host
                 && x.Port == endpoint.Port
                 && x.Path == endpoint.Path
                 && (excludeId == null || x.DeploymentId != excludeId),
            cancellationToken);

        if (endpointExists)
        {
            throw BusinessErrorException.Conflict("duplicate_admin_url", "该 Admin URL 已被其他实例使用。");
        }
    }
}
