using System.Text.Json;
using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.Gateway.Models;
using Mc609.Platform;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Mc609.Gateway.Services;

/// <summary>业务应用管理。应用只负责路由分组，删除时级联删除其路由。</summary>
public sealed class GatewayApplicationService(
    Mc609DbContext db,
    GatewayConfigWriter writer,
    AuditLogWriter audit,
    IClock clock)
{
    public async Task<IReadOnlyList<GatewayApplicationSummary>> ListAsync(CancellationToken cancellationToken)
    {
        var applications = await db.GatewayApplications
            .AsNoTracking()
            .Include(x => x.Routes)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        return applications.Select(GatewayModelMapper.ToSummary).ToList();
    }

    public async Task<GatewayApplicationDetail> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var application = await db.GatewayApplications
                              .AsNoTracking()
                              .Include(x => x.Routes)
                              .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                          ?? throw BusinessErrorException.NotFound("业务应用");

        var clusterIds = application.Routes.Select(route => route.ClusterId).Distinct().ToList();
        var clusters = await db.GatewayClusters
            .AsNoTracking()
            .Where(cluster => clusterIds.Contains(cluster.Id))
            .ToDictionaryAsync(cluster => cluster.Id, cancellationToken);

        var routes = application.Routes
            .OrderBy(route => route.Name)
            .Select(route => GatewayModelMapper.ToSummary(route, application, clusters[route.ClusterId]))
            .ToList();

        return new GatewayApplicationDetail(
            GatewayModelMapper.ToSummary(application),
            application.Description,
            routes);
    }

    public Task<GatewaySaveResult<GatewayApplicationDetail>> CreateAsync(
        CreateGatewayApplicationInput input,
        GatewayActor actor,
        CancellationToken cancellationToken)
    {
        var name = GatewayValidation.ValidateName(input.Name, "应用名称");
        var displayName = GatewayValidation.ValidateDisplayName(input.DisplayName, "显示名称");
        var description = GatewayValidation.ValidateDescription(input.Description);

        return writer.SaveAsync(
            async token =>
            {
                if (await db.GatewayApplications.AnyAsync(x => x.Name == name, token))
                {
                    throw BusinessErrorException.Conflict("name_conflict", "应用名称已被使用。");
                }

                var now = clock.UtcNow;
                var application = new GatewayApplication
                {
                    Id = Guid.CreateVersion7(),
                    Name = name,
                    DisplayName = displayName,
                    Description = description,
                    Enabled = input.Enabled,
                    CreatedAt = now,
                    UpdatedAt = now,
                };

                db.GatewayApplications.Add(application);
                await SaveWithNameConflictAsync(token);

                await WriteAuditAsync("gateway.application.created", actor, application.Id,
                    JsonSerializer.Serialize(new { application.Name, application.DisplayName }), token);

                return await GetAsync(application.Id, token);
            },
            actor.Id,
            cancellationToken);
    }

    public Task<GatewaySaveResult<GatewayApplicationDetail>> UpdateAsync(
        Guid id,
        UpdateGatewayApplicationInput input,
        GatewayActor actor,
        CancellationToken cancellationToken)
    {
        var name = GatewayValidation.ValidateName(input.Name, "应用名称");
        var displayName = GatewayValidation.ValidateDisplayName(input.DisplayName, "显示名称");
        var description = GatewayValidation.ValidateDescription(input.Description);

        return writer.SaveAsync(
            async token =>
            {
                var application = await db.GatewayApplications
                                      .FirstOrDefaultAsync(x => x.Id == id, token)
                                  ?? throw BusinessErrorException.NotFound("业务应用");

                if (await db.GatewayApplications.AnyAsync(
                        x => x.Id != id && x.Name == name,
                        token))
                {
                    throw BusinessErrorException.Conflict("name_conflict", "应用名称已被使用。");
                }

                var previousName = application.Name;
                application.Name = name;
                application.DisplayName = displayName;
                application.Description = description;
                application.Enabled = input.Enabled;
                application.UpdatedAt = clock.UtcNow;

                await SaveWithNameConflictAsync(token);
                await WriteAuditAsync("gateway.application.updated", actor, application.Id,
                    JsonSerializer.Serialize(new
                    {
                        previousName,
                        application.Name,
                        application.DisplayName,
                        application.Enabled,
                    }),
                    token);

                return await GetAsync(application.Id, token);
            },
            actor.Id,
            cancellationToken);
    }

    public Task<GatewaySaveResult<GatewayDeleteResult>> DeleteAsync(
        Guid id,
        GatewayActor actor,
        CancellationToken cancellationToken)
        => writer.SaveAsync(
            async token =>
            {
                var application = await db.GatewayApplications
                                      .Include(x => x.Routes)
                                      .FirstOrDefaultAsync(x => x.Id == id, token)
                                  ?? throw BusinessErrorException.NotFound("业务应用");

                var routeCount = application.Routes.Count;
                db.GatewayApplications.Remove(application);
                await SaveWithNameConflictAsync(token);

                await WriteAuditAsync("gateway.application.deleted", actor, id,
                    JsonSerializer.Serialize(new
                    {
                        application.Name,
                        cascadedRoutes = routeCount,
                    }),
                    token);

                return new GatewayDeleteResult(routeCount);
            },
            actor.Id,
            cancellationToken);

    private async Task SaveWithNameConflictAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("name_conflict", "应用名称已被使用。");
        }
        catch (DbUpdateConcurrencyException)
        {
            throw BusinessErrorException.Conflict(
                "concurrency_conflict",
                "该业务应用已被他人修改，请刷新后重试。");
        }
    }

    private Task WriteAuditAsync(
        string action,
        GatewayActor actor,
        Guid targetId,
        string detail,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_application",
            targetId.ToString(),
            detail,
            actor.Ip,
            cancellationToken);
}

public sealed record GatewayDeleteResult(int CascadedRoutes);
