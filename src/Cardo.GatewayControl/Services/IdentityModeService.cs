using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 部署身份模式切换：只允许在不存在不兼容保护类型的路由时切换；
/// 切换只改草稿语义，数据面在下一次发布后生效。
/// </summary>
public sealed class IdentityModeService(
    CardoDbContext db,
    DeploymentService deployments,
    ClusterLeaseStore leases,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<DeploymentSummary> UpdateAsync(
        Guid deploymentId,
        UpdateIdentityModeRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        var mode = request.Mode?.Trim().ToLowerInvariant() ?? string.Empty;

        if (!GatewayIdentityModes.IsValid(mode))
        {
            throw BusinessErrorException.Invalid(
                "invalid_identity_mode",
                "身份模式只能是 cardo、native 或 hybrid。");
        }

        if (string.Equals(mode, deployment.IdentityMode, StringComparison.Ordinal))
        {
            return (await deployments.GetAsync(deploymentId, cancellationToken)).Summary;
        }

        if (await db.GatewayReleases.AnyAsync(
                x => x.DeploymentId == deploymentId
                     && (x.Status == ReleaseStatuses.Queued || x.Status == ReleaseStatuses.Applying),
                cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "deployment_busy",
                "该部署有进行中的发布，请等待完成后再切换身份模式。");
        }

        if (await leases.IsHeldAsync(deploymentId, cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "deployment_busy",
                "该部署正在被发布或收敛任务占用，请稍后重试。");
        }

        var incompatible = await FindIncompatibleRoutesAsync(deploymentId, mode, cancellationToken);

        if (incompatible.Count > 0)
        {
            var names = string.Join('、', incompatible.Take(20).Select(x => x.Name));
            var suffix = incompatible.Count > 20 ? $" 等 {incompatible.Count} 条" : string.Empty;

            throw new BusinessErrorException(
                409,
                "identity_mode_blocked",
                $"身份模式 {mode} 与现有路由的保护类型不兼容：{names}{suffix}。请先迁移这些路由。",
                new Dictionary<string, string[]>
                {
                    ["routes"] = incompatible
                        .Select(x => $"{x.Name}（{x.Protection}）")
                        .ToArray(),
                });
        }

        RowVersion.Apply(db, deployment, request.Version);
        deployment.IdentityMode = mode;
        deployment.UpdatedAt = clock.UtcNow;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw RowVersion.Conflict();
        }

        await audit.WriteAsync(
            "gateway.deployment.identity_mode_changed",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            System.Text.Json.JsonSerializer.Serialize(new { mode }),
            actor.IpAddress,
            cancellationToken);

        return (await deployments.GetAsync(deploymentId, cancellationToken)).Summary;
    }

    private async Task<IReadOnlyList<IncompatibleRoute>> FindIncompatibleRoutesAsync(
        Guid deploymentId,
        string mode,
        CancellationToken cancellationToken)
    {
        var routes = db.GatewayRoutes
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId);

        routes = mode switch
        {
            GatewayIdentityModes.Cardo => routes.Where(x => x.Protection == RouteProtections.Native),
            GatewayIdentityModes.Native => routes.Where(
                x => x.Protection == RouteProtections.Bearer || x.Protection == RouteProtections.ApiKey),
            _ => routes.Where(x => false),
        };

        return await routes
            .OrderBy(x => x.Name)
            .Select(x => new IncompatibleRoute(x.Name, x.Protection))
            .ToListAsync(cancellationToken);
    }

    private sealed record IncompatibleRoute(string Name, string Protection);
}
