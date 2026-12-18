using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>部署级全局插件单例：系统生成插件与 cors 不允许挂全局。</summary>
public sealed class GlobalPluginService(
    CardoDbContext db,
    DeploymentService deployments,
    PluginSecretService pluginSecrets,
    PluginPolicyService pluginPolicies,
    IEnvironmentContext envContext,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<GlobalPluginResponse> GetAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);
        var row = await db.GatewayGlobalPlugins
            .FirstOrDefaultAsync(x => x.DeploymentId == deploymentId, cancellationToken);

        return row is null
            ? new GlobalPluginResponse(deploymentId, [], default, null)
            : new GlobalPluginResponse(
                row.DeploymentId,
                RouteModelJson.ParsePlugins(row.Plugins),
                row.UpdatedAt,
                RowVersion.Read(db, row));
    }

    public async Task<GlobalPluginResponse> SaveAsync(
        Guid deploymentId,
        GlobalPluginUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);
        if (envContext.IsResolved && !envContext.IsPlatformAdmin)
        {
            throw BusinessErrorException.Forbidden("platform_admin_required", "共享物理网关的全局插件仅平台管理员可修改。");
        }

        var policy = await pluginPolicies.GetAsync(deploymentId, cancellationToken);
        var schemas = policy.HttpSchemas;
        var plugins = PluginValidator.ValidateAndNormalize(
            request.Plugins?.ToJsonString(),
            new PluginValidationContext(PluginPositions.Global, false, null, schemas, policy));

        var now = clock.UtcNow;
        var row = await db.GatewayGlobalPlugins
            .FirstOrDefaultAsync(x => x.DeploymentId == deploymentId, cancellationToken);

        if (row is null)
        {
            row = new GatewayGlobalPlugin
            {
                DeploymentId = deploymentId,
                CreatedAt = now,
            };
            db.GatewayGlobalPlugins.Add(row);
        }
        else
        {
            RowVersion.Apply(db, row, request.Version);
        }

        await pluginSecrets.PrepareAsync(
            deploymentId,
            "global",
            deploymentId.ToString(),
            plugins,
            schemas,
            request.ClearPluginSecrets,
            cancellationToken,
            policy,
            PluginPositions.Global);

        row.Plugins = plugins.ToJsonString();
        row.UpdatedAt = now;
        row.UpdatedBy = actor.Id;

        if (plugins.Count == 0)
        {
            // 全局插件清空后编译不再产生 global_rule，补丁目标也随之消失。
            await ResourcePatchCleanup.RemoveAsync(
                db,
                deploymentId,
                SnapshotResourceKinds.GlobalRule,
                deploymentId.ToString(),
                cancellationToken);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw RowVersion.Conflict();
        }

        await audit.WriteAsync(
            "gateway.global_plugin.updated",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new { plugins = plugins.Select(x => x.Key).ToList() }),
            actor.IpAddress,
            cancellationToken);

        return await GetAsync(deploymentId, cancellationToken);
    }
}
