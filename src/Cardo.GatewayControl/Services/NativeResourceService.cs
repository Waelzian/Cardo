using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 原生 service/plugin_config/proto 的草稿管理：高级模式门禁、保存期 schema 校验、
/// 从数据面导入。发布/观测/回滚由统一发布链路负责。
/// </summary>
public sealed class NativeResourceService(
    CardoDbContext db,
    DeploymentService deployments,
    GatewayGrantService grants,
    IEnvironmentContext envContext,
    NativeResourceFactory factory,
    DeploymentCredentialStore credentials,
    IGatewayAdminEndpointSelector adminEndpoints,
    IGatewayDataPlane apisix,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<NativeResourceListResponse> ListAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);

        var resources = await db.GatewayNativeResources
            .Include(x => x.Secrets)
            .Where(x => x.DeploymentId == deploymentId)
            .OrderBy(x => x.Kind)
            .ThenBy(x => x.ResourceId)
            .ToListAsync(cancellationToken);

        var patchCount = await db.GatewayResourcePatches
            .CountAsync(x => x.DeploymentId == deploymentId, cancellationToken);

        return new NativeResourceListResponse(
            deploymentId,
            deployment.NativeResourcesEnabled,
            patchCount,
            resources.Select(x => NativeResourceMapper.ToResponse(db, x)).ToList());
    }

    public async Task<NativeResourceResponse> GetAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        CancellationToken cancellationToken)
    {
        var resource = await FindAsync(deploymentId, kind, resourceId, cancellationToken);
        return NativeResourceMapper.ToResponse(db, resource);
    }

    public async Task<NativeResourceWriteResponse> CreateAsync(
        Guid deploymentId,
        CreateNativeResourceRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        await EnsureNativeAllowedAsync(deploymentId, cancellationToken);
        NativeModeGuard.EnsureEnabled(deployment);

        var (kind, resourceId) = NativeResourceRules.ValidateIdentity(request.Kind, request.ResourceId);

        if (await ExistsAsync(deploymentId, kind, resourceId, cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "native_resource_exists",
                $"{kind} {resourceId} 已存在；请编辑现有资源或换一个 ID。");
        }

        var (resource, validation) = await factory.CreateAsync(
            deployment,
            kind,
            resourceId,
            request.Body,
            request.SecretFields,
            request.Enabled ?? true,
            NativeResourceSources.Manual,
            actor,
            cancellationToken);

        db.GatewayNativeResources.Add(resource);
        await SaveAsync(cancellationToken);
        await NativeResourceAudit.WriteAsync(
            audit, "gateway.native_resource.created", deploymentId, resource, actor, cancellationToken);

        return new NativeResourceWriteResponse(
            NativeResourceMapper.ToResponse(db, resource),
            validation.Warnings,
            validation.Validated);
    }

    public async Task<NativeResourceWriteResponse> UpdateAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        UpdateNativeResourceRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        await EnsureNativeAllowedAsync(deploymentId, cancellationToken);
        NativeModeGuard.EnsureEnabled(deployment);

        var resource = await FindAsync(deploymentId, kind, resourceId, cancellationToken);
        var body = NativeResourceRules.RequireBody(request.Body);

        RowVersion.Apply(db, resource, request.Version);
        await factory.PrepareSecretsAsync(resource, body, request.SecretFields, cancellationToken);

        resource.Body = body.ToJsonString();
        resource.Hash = ResourceNormalizer.Hash(body);
        resource.Dependencies = JsonSerializer.Serialize(NativeResourceCompiler.DeriveDependencies(body));

        if (request.Enabled is { } enabled)
        {
            resource.Enabled = enabled;
        }

        resource.UpdatedAt = clock.UtcNow;

        var probe = NativeResourceRules.BuildProbe(body, resourceId, deploymentId);
        var validation = await factory.ValidateAsync(deployment, kind, probe, cancellationToken);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw RowVersion.Conflict();
        }

        await NativeResourceAudit.WriteAsync(
            audit, "gateway.native_resource.updated", deploymentId, resource, actor, cancellationToken);

        return new NativeResourceWriteResponse(
            NativeResourceMapper.ToResponse(db, resource),
            validation.Warnings,
            validation.Validated);
    }

    public async Task DeleteAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        await EnsureNativeAllowedAsync(deploymentId, cancellationToken);
        NativeModeGuard.EnsureEnabled(deployment);

        var resource = await FindAsync(deploymentId, kind, resourceId, cancellationToken);
        db.GatewayNativeResources.Remove(resource);
        await db.SaveChangesAsync(cancellationToken);

        await NativeResourceAudit.WriteAsync(
            audit, "gateway.native_resource.deleted", deploymentId, resource, actor, cancellationToken);
    }

    public async Task<NativeResourceWriteResponse> ImportAsync(
        Guid deploymentId,
        ImportNativeResourceRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        await EnsureNativeAllowedAsync(deploymentId, cancellationToken);
        NativeModeGuard.EnsureEnabled(deployment);

        var (kind, resourceId) = NativeResourceRules.ValidateIdentity(request.Kind, request.ResourceId);

        if (await ExistsAsync(deploymentId, kind, resourceId, cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "native_resource_exists",
                $"{kind} {resourceId} 已在 Cardo 中纳管。");
        }

        var keys = await credentials.FindAsync(deploymentId, cancellationToken)
                   ?? throw BusinessErrorException.Conflict(
                       "data_plane_unreachable",
                       "缺少部署 Admin/Viewer 凭据，无法从数据面导入。");

        var connection = new ApisixConnection(
            await adminEndpoints.ResolveAsync(deployment, cancellationToken),
            keys.AdminKey,
            keys.ViewerKey);
        ApisixResourceRead read;

        try
        {
            read = await apisix.GetResourceAsync(connection, kind, resourceId, cancellationToken);
        }
        catch (Exception ex) when (ex is ApisixException or HttpRequestException)
        {
            throw BusinessErrorException.Conflict(
                "data_plane_unreachable",
                $"无法读取数据面资源：{ex.Message}");
        }

        if (read.StatusCode == 404)
        {
            throw BusinessErrorException.NotFound("数据面资源");
        }

        if (!read.Ok || read.Value is not JsonObject live)
        {
            throw BusinessErrorException.Conflict(
                "data_plane_unreachable",
                read.Error ?? "无法读取数据面资源。");
        }

        var body = NativeResourceRules.StripSystemFields(live);
        NativeResourceRules.ValidateForeignLabels(body, deploymentId);

        var (resource, validation) = await factory.CreateAsync(
            deployment,
            kind,
            resourceId,
            body,
            [],
            true,
            NativeResourceSources.Imported,
            actor,
            cancellationToken);

        db.GatewayNativeResources.Add(resource);
        await SaveAsync(cancellationToken);
        await NativeResourceAudit.WriteAsync(
            audit, "gateway.native_resource.imported", deploymentId, resource, actor, cancellationToken);

        return new NativeResourceWriteResponse(
            NativeResourceMapper.ToResponse(db, resource),
            validation.Warnings,
            validation.Validated);
    }

    private Task<bool> ExistsAsync(Guid deploymentId, string kind, string resourceId, CancellationToken cancellationToken)
        => db.GatewayNativeResources.AnyAsync(
            x => x.DeploymentId == deploymentId && x.Kind == kind && x.ResourceId == resourceId,
            cancellationToken);

    private async Task<GatewayNativeResource> FindAsync(
        Guid deploymentId,
        string kind,
        string resourceId,
        CancellationToken cancellationToken)
    {
        var normalizedKind = kind?.Trim().ToLowerInvariant() ?? string.Empty;

        return await db.GatewayNativeResources
                   .Include(x => x.Secrets)
                   .FirstOrDefaultAsync(
                       x => x.DeploymentId == deploymentId
                            && x.Kind == normalizedKind
                            && x.ResourceId == resourceId,
                       cancellationToken)
               ?? throw BusinessErrorException.NotFound("原生资源");
    }

    private async Task EnsureNativeAllowedAsync(Guid deploymentId, CancellationToken ct)
    {
        var grant = await grants.RequireGrantAsync(deploymentId, envContext.EnvironmentId, envContext.IsPlatformAdmin, ct);
        if (!grant.AllowNativeResources)
            throw BusinessErrorException.Forbidden("gateway_grant_native_denied", "当前环境未被授权在此网关上操作原生资源。");
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict(
                "native_resource_exists",
                "同一部署下已存在相同类型与 ID 的原生资源。");
        }
    }
}
