using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>部署级原生资源开关：仅允许在清空资源与补丁后关闭。</summary>
public sealed class NativeResourceSettingsService(
    CardoDbContext db,
    DeploymentService deployments,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<NativeResourceSettingsResponse> UpdateAsync(
        Guid deploymentId,
        NativeResourceSettingsRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        RowVersion.Apply(db, deployment, request.Version);

        var resourceCount = await db.GatewayNativeResources
            .CountAsync(x => x.DeploymentId == deploymentId, cancellationToken);
        var patchCount = await db.GatewayResourcePatches
            .CountAsync(x => x.DeploymentId == deploymentId, cancellationToken);

        if (!request.Enabled && (resourceCount > 0 || patchCount > 0))
        {
            throw BusinessErrorException.Conflict(
                "native_resources_in_use",
                $"关闭前请先删除 {resourceCount} 个原生资源与 {patchCount} 个字段补丁。");
        }

        if (deployment.NativeResourcesEnabled == request.Enabled)
        {
            return new NativeResourceSettingsResponse(request.Enabled, resourceCount, patchCount);
        }

        deployment.NativeResourcesEnabled = request.Enabled;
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
            request.Enabled
                ? "gateway.native_resources.enabled"
                : "gateway.native_resources.disabled",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new { enabled = request.Enabled }),
            actor.IpAddress,
            cancellationToken);

        return new NativeResourceSettingsResponse(request.Enabled, resourceCount, patchCount);
    }
}
