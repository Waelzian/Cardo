using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 受管资源字段补丁：目标存在性、保护字段与插件安全由编译统一校验；
/// 保存时冻结补丁、编译整部署、再对合并结果做一次 APISIX schema 校验。
/// </summary>
public sealed class ResourcePatchService(
    CardoDbContext db,
    DeploymentService deployments,
    GatewayCompilationService compilation,
    GatewaySchemaValidator validator,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<ResourcePatchResponse> GetAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var row = await db.GatewayResourcePatches
            .FirstOrDefaultAsync(
                x => x.DeploymentId == deploymentId && x.Kind == kind && x.ResourceId == resourceId,
                cancellationToken);

        return row is null
            ? new ResourcePatchResponse(kind, resourceId, new JsonObject(), null, null, null)
            : ToResponse(row);
    }

    public async Task<SaveResourcePatchResponse> SaveAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        SaveResourcePatchRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        NativeModeGuard.EnsureEnabled(deployment);

        if (!PatchRules.IsPatchable(kind))
        {
            throw BusinessErrorException.Invalid(
                "patch_kind_invalid",
                $"资源类型 {kind} 不接受字段补丁。");
        }

        if (request.Patch is not JsonObject patch)
        {
            throw BusinessErrorException.Invalid("patch_invalid", "补丁必须是 JSON 对象。");
        }

        if (!await TargetExistsAsync(deploymentId, kind, resourceId, cancellationToken))
        {
            throw BusinessErrorException.NotFound("补丁目标资源");
        }

        var row = await db.GatewayResourcePatches
            .FirstOrDefaultAsync(
                x => x.DeploymentId == deploymentId && x.Kind == kind && x.ResourceId == resourceId,
                cancellationToken);

        if (row is null)
        {
            row = new GatewayResourcePatch
            {
                DeploymentId = deploymentId,
                Kind = kind,
                ResourceId = resourceId,
            };
            db.GatewayResourcePatches.Add(row);
        }
        else
        {
            RowVersion.Apply(db, row, request.Version);
        }

        row.Patch = patch.ToJsonString();
        row.UpdatedAt = clock.UtcNow;
        row.UpdatedBy = actor.Id;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        var compiled = await compilation.CompileAsync(deploymentId, cancellationToken);
        var issues = compiled.Blocking
            .Where(x => x.Kind == kind && x.ResourceId == resourceId)
            .ToList();

        if (issues.Count > 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw BusinessErrorException.Invalid(
                issues[0].Code,
                string.Join("；", issues.Select(x => x.Message)));
        }

        var resource = compiled.AllResources
            .FirstOrDefault(x => x.Kind == kind && x.ResourceId == resourceId);

        if (resource is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw BusinessErrorException.Invalid(
                "patch_invalid",
                "补丁合并后没有生成可发布的资源；请检查目标对象是否启用。");
        }

        SchemaValidationOutcome validation;

        try
        {
            validation = await validator.ValidateAsync(
                deployment,
                kind,
                (JsonObject)resource.Body,
                resource.Secrets,
                cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }

        await transaction.CommitAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.resource_patch.saved",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new { kind, resourceId }),
            actor.IpAddress,
            cancellationToken);

        return new SaveResourcePatchResponse(ToResponse(row), compiled.Warnings, validation.Validated);
    }

    public async Task DeleteAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        NativeModeGuard.EnsureEnabled(deployment);

        var row = await db.GatewayResourcePatches
            .FirstOrDefaultAsync(
                x => x.DeploymentId == deploymentId && x.Kind == kind && x.ResourceId == resourceId,
                cancellationToken);

        if (row is null)
        {
            return;
        }

        db.GatewayResourcePatches.Remove(row);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "gateway.resource_patch.deleted",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new { kind, resourceId }),
            actor.IpAddress,
            cancellationToken);
    }

    private async Task<bool> TargetExistsAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        CancellationToken cancellationToken)
        => kind switch
        {
            SnapshotResourceKinds.Route => Guid.TryParse(resourceId, out var routeId)
                && await db.GatewayRoutes.AnyAsync(
                    x => x.Id == routeId && x.DeploymentId == deploymentId && x.Kind == RouteKinds.Http,
                    cancellationToken),
            SnapshotResourceKinds.StreamRoute => Guid.TryParse(resourceId, out var streamId)
                && await db.GatewayRoutes.AnyAsync(
                    x => x.Id == streamId && x.DeploymentId == deploymentId && x.Kind == RouteKinds.Stream,
                    cancellationToken),
            SnapshotResourceKinds.Upstream => Guid.TryParse(resourceId, out var clusterId)
                && await db.GatewayUpstreamClusters.AnyAsync(
                    x => x.Id == clusterId && x.DeploymentId == deploymentId,
                    cancellationToken),
            SnapshotResourceKinds.Ssl => Guid.TryParse(resourceId, out var certificateId)
                && await db.GatewayCertificates.AnyAsync(
                    x => x.Id == certificateId && x.DeploymentId == deploymentId,
                    cancellationToken),
            SnapshotResourceKinds.Consumer => await db.GatewayConsumers.AnyAsync(
                x => x.Username == resourceId && x.DeploymentId == deploymentId,
                cancellationToken),
            SnapshotResourceKinds.ConsumerGroup => Guid.TryParse(resourceId, out var groupId)
                && await db.GatewayConsumerGroups.AnyAsync(
                    x => x.Id == groupId && x.DeploymentId == deploymentId,
                    cancellationToken),
            SnapshotResourceKinds.GlobalRule => await GlobalRuleExistsAsync(
                deploymentId,
                resourceId,
                cancellationToken),
            SnapshotResourceKinds.PluginMetadata => await db.GatewayPluginMetadata.AnyAsync(
                x => x.DeploymentId == deploymentId && x.PluginName == resourceId,
                cancellationToken),
            _ => false,
        };

    private async Task<bool> GlobalRuleExistsAsync(
        Guid deploymentId,
        string resourceId,
        CancellationToken cancellationToken)
    {
        if (resourceId != deploymentId.ToString())
        {
            return false;
        }

        var row = await db.GatewayGlobalPlugins
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.DeploymentId == deploymentId, cancellationToken);

        return row is not null && RouteModelJson.ParsePlugins(row.Plugins).Count > 0;
    }

    private ResourcePatchResponse ToResponse(GatewayResourcePatch row)
    {
        JsonNode patch;

        try
        {
            patch = JsonNode.Parse(row.Patch) ?? new JsonObject();
        }
        catch (JsonException)
        {
            patch = new JsonObject();
        }

        return new ResourcePatchResponse(
            row.Kind,
            row.ResourceId,
            patch,
            row.UpdatedAt,
            row.UpdatedBy,
            RowVersion.Read(db, row));
    }
}
