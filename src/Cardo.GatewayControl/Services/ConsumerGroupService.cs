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

/// <summary>消费者组：消费者集合与组级插件；只允许非认证插件。</summary>
public sealed class ConsumerGroupService(
    CardoDbContext db,
    DeploymentService deployments,
    PluginSecretService pluginSecrets,
    PluginPolicyService pluginPolicies,
    Background.CredentialSyncService credentialSync,
    IEnvironmentContext envContext,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PagedResponse<ConsumerGroupResponse>> ListAsync(
        Guid deploymentId,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var source = db.GatewayConsumerGroups
            .Include(x => x.Consumers)
            .Where(x => x.DeploymentId == deploymentId && x.EnvironmentId == envContext.EnvironmentId);

        if (query.NormalizedSearch is { } search)
        {
            source = source.Where(x => EF.Functions.ILike(x.Name, $"%{search}%"));
        }

        var total = await source.CountAsync(cancellationToken);
        var groups = await source
            .OrderBy(x => x.Name)
            .Skip((query.NormalizedPage - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        var groupIds = groups.Select(x => x.Id).ToList();
        var bindingCounts = await db.GatewayRouteConsumerBindings
            .Where(x => x.ConsumerGroupId != null && groupIds.Contains(x.ConsumerGroupId.Value))
            .GroupBy(x => x.ConsumerGroupId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, cancellationToken);

        return new PagedResponse<ConsumerGroupResponse>(
            groups.Select(x => ToResponse(db, x, bindingCounts.GetValueOrDefault(x.Id))).ToList(),
            total);
    }

    public async Task<ConsumerGroupResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var group = await FindAsync(id, cancellationToken);
        var bindingCount = await db.GatewayRouteConsumerBindings.CountAsync(
            x => x.ConsumerGroupId == id,
            cancellationToken);

        return ToResponse(db, group, bindingCount);
    }

    public async Task<ConsumerGroupResponse> CreateAsync(
        Guid deploymentId,
        ConsumerGroupUpsertRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var name = GatewayValidation.RequiredText(request.Name, 100, "消费者组名称");
        var policy = await pluginPolicies.GetAsync(deploymentId, cancellationToken);
        var schemas = policy.HttpSchemas;
        var plugins = ValidatePlugins(request.Plugins, schemas, policy);

        if (await db.GatewayConsumerGroups.AnyAsync(
                x => x.DeploymentId == deploymentId
                     && x.EnvironmentId == envContext.EnvironmentId
                     && x.Name == name,
                cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_consumer_group", "该部署下已存在同名消费者组。");
        }

        var now = clock.UtcNow;
        var group = new GatewayConsumerGroup
        {
            Id = Guid.CreateVersion7(),
            EnvironmentId = envContext.EnvironmentId,
            DeploymentId = deploymentId,
            Name = name,
            Description = GatewayValidation.OptionalText(request.Description, 500, "消费者组描述"),
            Enabled = request.Enabled,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actor.Id,
        };

        await pluginSecrets.PrepareAsync(
            deploymentId,
            "consumer_group",
            group.Id.ToString(),
            plugins,
            schemas,
            request.ClearPluginSecrets,
            cancellationToken,
            policy,
            PluginPositions.ConsumerGroup);
        group.Plugins = plugins.ToJsonString();

        db.GatewayConsumerGroups.Add(group);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_consumer_group", "该部署下已存在同名消费者组。");
        }

        await WriteAuditAsync("gateway.consumer_group.created", group.Id, actor, cancellationToken);
        return await GetAsync(group.Id, cancellationToken);
    }

    public async Task<ConsumerGroupResponse> UpdateAsync(
        Guid id,
        UpdateConsumerGroupRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var group = await FindAsync(id, cancellationToken);
        await deployments.FindAsync(group.DeploymentId, cancellationToken);
        var wasEnabled = group.Enabled;
        var name = GatewayValidation.RequiredText(request.Group.Name, 100, "消费者组名称");
        var policy = await pluginPolicies.GetAsync(group.DeploymentId, cancellationToken);
        var schemas = policy.HttpSchemas;
        var plugins = ValidatePlugins(request.Group.Plugins, schemas, policy);

        if (await db.GatewayConsumerGroups.AnyAsync(
                x => x.DeploymentId == group.DeploymentId
                     && x.EnvironmentId == group.EnvironmentId
                     && x.Name == name
                     && x.Id != id,
                cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_consumer_group", "该部署下已存在同名消费者组。");
        }

        RowVersion.Apply(db, group, request.Version);
        group.Name = name;
        group.Description = GatewayValidation.OptionalText(request.Group.Description, 500, "消费者组描述");
        group.Enabled = request.Group.Enabled;
        group.UpdatedAt = clock.UtcNow;

        await pluginSecrets.PrepareAsync(
            group.DeploymentId,
            "consumer_group",
            group.Id.ToString(),
            plugins,
            schemas,
            request.Group.ClearPluginSecrets,
            cancellationToken,
            policy,
            PluginPositions.ConsumerGroup);
        group.Plugins = plugins.ToJsonString();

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
            throw BusinessErrorException.Conflict("duplicate_consumer_group", "该部署下已存在同名消费者组。");
        }

        if (wasEnabled && !group.Enabled)
        {
            credentialSync.Notify(group.DeploymentId);
        }

        await WriteAuditAsync("gateway.consumer_group.updated", group.Id, actor, cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var group = await FindAsync(id, cancellationToken);
        await deployments.FindAsync(group.DeploymentId, cancellationToken);

        if (group.Consumers.Count > 0)
        {
            throw BusinessErrorException.Conflict(
                "consumer_group_in_use",
                "消费者组仍包含消费者，请先移出或删除消费者。");
        }

        var routes = await db.GatewayRouteConsumerBindings
            .Where(x => x.ConsumerGroupId == id)
            .Select(x => x.Route!.Name)
            .Take(10)
            .ToListAsync(cancellationToken);

        if (routes.Count > 0)
        {
            throw BusinessErrorException.Conflict(
                "consumer_group_in_use",
                $"消费者组仍被路由绑定：{string.Join('、', routes)}。");
        }

        db.GatewayConsumerGroups.Remove(group);
        await ResourcePatchCleanup.RemoveAsync(
            db,
            group.DeploymentId,
            SnapshotResourceKinds.ConsumerGroup,
            group.Id.ToString(),
            cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.consumer_group.deleted", id, actor, cancellationToken);
    }

    internal async Task<GatewayConsumerGroup> FindAsync(Guid id, CancellationToken cancellationToken)
        => await db.GatewayConsumerGroups
               .Include(x => x.Consumers)
               .FirstOrDefaultAsync(
                   x => x.Id == id && x.EnvironmentId == envContext.EnvironmentId,
                   cancellationToken)
           ?? throw BusinessErrorException.NotFound("消费者组");

    private static JsonObject ValidatePlugins(
        JsonObject? plugins,
        IReadOnlyDictionary<string, JsonObject> schemas,
        PluginPolicySnapshot policy)
        => PluginValidator.ValidateAndNormalize(
            plugins?.ToJsonString(),
            new PluginValidationContext(
                PluginPositions.ConsumerGroup,
                false,
                null,
                schemas,
                policy));

    private static ConsumerGroupResponse ToResponse(
        CardoDbContext db,
        GatewayConsumerGroup group,
        int bindingCount)
        => new(
            group.Id,
            group.DeploymentId,
            group.Name,
            group.Description,
            RouteModelJson.ParsePlugins(group.Plugins),
            group.Enabled,
            group.Consumers.Count,
            bindingCount,
            group.CreatedAt,
            group.UpdatedAt,
            RowVersion.Read(db, group));

    private Task WriteAuditAsync(
        string action,
        Guid targetId,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_consumer_group",
            targetId.ToString(),
            null,
            actor.IpAddress,
            cancellationToken);
}
