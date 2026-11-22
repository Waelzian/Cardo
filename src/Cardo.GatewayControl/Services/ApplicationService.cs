using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 部署内的业务应用。可选绑定一个 IdP 资源；应用下 bearer 路由的 Scope 必须属于该资源。
/// 应用停用即剔除其全部路由，删除要求没有路由。
/// </summary>
public sealed class ApplicationService(
    CardoDbContext db,
    DeploymentService deployments,
    IResourceCatalog catalog,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PagedResponse<ApplicationResponse>> ListAsync(
        Guid deploymentId,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var source = db.GatewayApplications.Where(x => x.DeploymentId == deploymentId);

        if (query.NormalizedSearch is { } search)
        {
            source = source.Where(x => EF.Functions.ILike(x.Name, $"%{search}%"));
        }

        var total = await source.CountAsync(cancellationToken);
        var applications = await source
            .OrderBy(x => x.Name)
            .Skip((query.NormalizedPage - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        var ids = applications.Select(x => x.Id).ToList();
        var routeCounts = await db.GatewayRoutes
            .Where(x => ids.Contains(x.ApplicationId))
            .GroupBy(x => x.ApplicationId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, cancellationToken);

        var resources = await ResourceNamesAsync(cancellationToken);

        return new PagedResponse<ApplicationResponse>(
            applications.Select(x => ToResponse(
                db,
                x,
                routeCounts.GetValueOrDefault(x.Id),
                ResourceName(resources, x.ResourceIdentifier))).ToList(),
            total);
    }

    public async Task<ApplicationResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var application = await FindAsync(id, cancellationToken);
        var routeCount = await db.GatewayRoutes.CountAsync(x => x.ApplicationId == id, cancellationToken);
        var resources = await ResourceNamesAsync(cancellationToken);

        return ToResponse(db, application, routeCount, ResourceName(resources, application.ResourceIdentifier));
    }

    public async Task<ApplicationResponse> CreateAsync(
        Guid deploymentId,
        CreateApplicationRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);
        var name = GatewayValidation.RequiredText(request.Name, 100, "应用名称");
        var resource = await ResolveResourceAsync(request.ResourceIdentifier, cancellationToken);

        await EnsureNameAvailableAsync(deploymentId, null, name, cancellationToken);

        var now = clock.UtcNow;
        var application = new GatewayApplication
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deploymentId,
            Name = name,
            Description = GatewayValidation.OptionalText(request.Description, 500, "应用描述"),
            ResourceIdentifier = resource?.Identifier,
            Enabled = request.Enabled,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actor.Id,
        };

        db.GatewayApplications.Add(application);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_application", "该部署下已存在同名应用。");
        }

        await WriteAuditAsync("gateway.application.created", application.Id, actor, cancellationToken);
        await db.Entry(application).ReloadAsync(cancellationToken);
        return ToResponse(db, application, 0, resource?.DisplayName);
    }

    public async Task<ApplicationResponse> UpdateAsync(
        Guid id,
        UpdateApplicationRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var application = await FindAsync(id, cancellationToken);
        var name = GatewayValidation.RequiredText(request.Name, 100, "应用名称");
        var resource = await ResolveResourceAsync(request.ResourceIdentifier, cancellationToken);

        await EnsureNameAvailableAsync(application.DeploymentId, id, name, cancellationToken);
        await EnsureRoutesCompatibleAsync(application.Id, resource, cancellationToken);

        RowVersion.Apply(db, application, request.Version);
        application.Name = name;
        application.Description = GatewayValidation.OptionalText(request.Description, 500, "应用描述");
        application.ResourceIdentifier = resource?.Identifier;
        application.Enabled = request.Enabled;
        application.UpdatedAt = clock.UtcNow;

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
            throw BusinessErrorException.Conflict("duplicate_application", "该部署下已存在同名应用。");
        }

        await WriteAuditAsync("gateway.application.updated", application.Id, actor, cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var application = await FindAsync(id, cancellationToken);
        var routes = await db.GatewayRoutes
            .Where(x => x.ApplicationId == id)
            .Select(x => x.Name)
            .Take(10)
            .ToListAsync(cancellationToken);

        if (routes.Count > 0)
        {
            throw BusinessErrorException.Conflict(
                "application_has_routes",
                $"该应用仍被路由引用：{string.Join('、', routes)}。");
        }

        db.GatewayApplications.Remove(application);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.application.deleted", id, actor, cancellationToken);
    }

    internal async Task<GatewayApplication> FindAsync(Guid id, CancellationToken cancellationToken)
        => await db.GatewayApplications
               .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
           ?? throw BusinessErrorException.NotFound("业务应用");

    private async Task EnsureNameAvailableAsync(
        Guid deploymentId,
        Guid? excludeId,
        string name,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayApplications.AnyAsync(
            x => x.DeploymentId == deploymentId
                 && x.Name == name
                 && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("duplicate_application", "该部署下已存在同名应用。");
        }
    }

    private async Task<CatalogResource?> ResolveResourceAsync(
        string? identifier,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(identifier))
        {
            return null;
        }

        var value = identifier.Trim();

        if (!CardoResourceIdentifiers.IsValid(value))
        {
            throw BusinessErrorException.Invalid(
                "invalid_resource",
                "资源标识必须使用 urn:cardo:resource:<slug> 格式。");
        }

        var resource = await catalog.FindAsync(value, cancellationToken)
                       ?? throw BusinessErrorException.Invalid("invalid_resource", "绑定的业务资源不存在。");

        if (!resource.Enabled)
        {
            throw BusinessErrorException.Conflict("resource_disabled", "绑定的业务资源已停用。");
        }

        return resource;
    }

    /// <summary>应用改绑资源时必须重新校验其 bearer 路由的 Scope 仍属于新资源。</summary>
    private async Task EnsureRoutesCompatibleAsync(
        Guid applicationId,
        CatalogResource? resource,
        CancellationToken cancellationToken)
    {
        var scopes = resource?.Scopes.ToHashSet(StringComparer.Ordinal) ?? [];
        var routes = await db.GatewayRoutes
            .Where(x => x.ApplicationId == applicationId && x.Protection == RouteProtections.Bearer)
            .ToListAsync(cancellationToken);

        foreach (var route in routes)
        {
            if (resource is null)
            {
                throw BusinessErrorException.Conflict(
                    "application_resource_required",
                    $"路由 {route.Name} 是 bearer 路由，应用必须绑定业务资源。");
            }

            var methodScopes = Models.RouteModelJson.ParseMethodScopes(route.MethodScopes);
            var invalid = methodScopes
                .SelectMany(x => x.Value)
                .FirstOrDefault(scope => !scopes.Contains(scope));

            if (invalid is not null)
            {
                throw BusinessErrorException.Conflict(
                    "scope_not_in_resource",
                    $"路由 {route.Name} 的 Scope {invalid} 不属于资源 {resource.DisplayName}。");
            }
        }
    }

    private async Task<Dictionary<string, string>> ResourceNamesAsync(CancellationToken cancellationToken)
    {
        var resources = await catalog.ListAsync(cancellationToken);
        return resources.ToDictionary(x => x.Identifier, x => x.DisplayName, StringComparer.Ordinal);
    }

    private static string? ResourceName(
        IReadOnlyDictionary<string, string> resources,
        string? identifier)
        => identifier is null ? null : resources.GetValueOrDefault(identifier);

    private static ApplicationResponse ToResponse(
        CardoDbContext db,
        GatewayApplication application,
        int routeCount,
        string? resourceDisplayName)
        => new(
            application.Id,
            application.DeploymentId,
            application.Name,
            application.Description,
            application.ResourceIdentifier,
            resourceDisplayName,
            application.Enabled,
            routeCount,
            application.CreatedAt,
            application.UpdatedAt,
            RowVersion.Read(db, application));

    private Task WriteAuditAsync(
        string action,
        Guid targetId,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_application",
            targetId.ToString(),
            null,
            actor.IpAddress,
            cancellationToken);
}
