using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>部署级消费者：username 不可变并作为 APISIX 标识；删除前检查路由绑定。</summary>
public sealed class ConsumerService(
    CardoDbContext db,
    DeploymentService deployments,
    Background.CredentialSyncService credentialSync,
    IEnvironmentContext envContext,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<PagedResponse<ConsumerResponse>> ListAsync(
        Guid deploymentId,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var source = db.GatewayConsumers
            .Include(x => x.ConsumerGroup)
            .Include(x => x.Credentials)
            .Where(x => x.DeploymentId == deploymentId && x.EnvironmentId == envContext.EnvironmentId);

        if (query.NormalizedSearch is { } search)
        {
            source = source.Where(x => EF.Functions.ILike(x.Username, $"%{search}%")
                                       || EF.Functions.ILike(x.DisplayName, $"%{search}%"));
        }

        var total = await source.CountAsync(cancellationToken);
        var consumers = await source
            .OrderBy(x => x.Username)
            .Skip((query.NormalizedPage - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        var bindingCounts = await db.GatewayRouteConsumerBindings
            .Where(x => x.ConsumerId != null && consumers.Select(c => c.Id).Contains(x.ConsumerId!.Value))
            .GroupBy(x => x.ConsumerId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, cancellationToken);

        return new PagedResponse<ConsumerResponse>(
            consumers.Select(x => ToResponse(db, x, bindingCounts.GetValueOrDefault(x.Id))).ToList(),
            total);
    }

    public async Task<ConsumerResponse> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var consumer = await FindAsync(id, cancellationToken);
        var bindingCount = await db.GatewayRouteConsumerBindings.CountAsync(
            x => x.ConsumerId == id,
            cancellationToken);

        return ToResponse(db, consumer, bindingCount);
    }

    public async Task<ConsumerResponse> CreateAsync(
        Guid deploymentId,
        CreateConsumerRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var username = ValidateUsername(request.Username);
        var displayName = GatewayValidation.RequiredText(request.DisplayName, 100, "消费者名称");
        var groupId = await ValidateGroupAsync(request.ConsumerGroupId, deploymentId, cancellationToken);

        if (await db.GatewayConsumers.AnyAsync(
                x => x.DeploymentId == deploymentId
                     && x.EnvironmentId == envContext.EnvironmentId
                     && x.Username == username,
                cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_consumer", "该部署下已存在同名消费者。");
        }

        var now = clock.UtcNow;
        var consumer = new GatewayConsumer
        {
            Id = Guid.CreateVersion7(),
            EnvironmentId = envContext.EnvironmentId,
            DeploymentId = deploymentId,
            Username = username,
            DisplayName = displayName,
            Enabled = request.Enabled,
            ConsumerGroupId = groupId,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actor.Id,
        };

        db.GatewayConsumers.Add(consumer);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_consumer", "该部署下已存在同名消费者。");
        }

        await WriteAuditAsync("gateway.consumer.created", consumer.Id, actor, cancellationToken);
        return await GetAsync(consumer.Id, cancellationToken);
    }

    public async Task<ConsumerResponse> UpdateAsync(
        Guid id,
        UpdateConsumerRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var consumer = await FindAsync(id, cancellationToken);
        await deployments.FindAsync(consumer.DeploymentId, cancellationToken);
        var wasEnabled = consumer.Enabled;
        var displayName = GatewayValidation.RequiredText(request.DisplayName, 100, "消费者名称");
        var groupId = await ValidateGroupAsync(
            request.ConsumerGroupId,
            consumer.DeploymentId,
            cancellationToken);

        RowVersion.Apply(db, consumer, request.Version);
        consumer.DisplayName = displayName;
        consumer.Enabled = request.Enabled;
        consumer.ConsumerGroupId = groupId;
        consumer.UpdatedAt = clock.UtcNow;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw RowVersion.Conflict();
        }

        if (wasEnabled && !consumer.Enabled)
        {
            credentialSync.Notify(consumer.DeploymentId);
        }

        await WriteAuditAsync("gateway.consumer.updated", consumer.Id, actor, cancellationToken);
        return await GetAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var consumer = await FindAsync(id, cancellationToken);
        await deployments.FindAsync(consumer.DeploymentId, cancellationToken);

        var routes = await db.GatewayRouteConsumerBindings
            .Where(x => x.ConsumerId == id)
            .Select(x => x.Route!.Name)
            .Take(10)
            .ToListAsync(cancellationToken);

        if (routes.Count > 0)
        {
            throw BusinessErrorException.Conflict(
                "consumer_in_use",
                $"消费者仍被路由绑定：{string.Join('、', routes)}。");
        }

        var deploymentId = consumer.DeploymentId;
        db.GatewayConsumers.Remove(consumer);
        await ResourcePatchCleanup.RemoveAsync(
            db,
            deploymentId,
            SnapshotResourceKinds.Consumer,
            consumer.Username,
            cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        credentialSync.Notify(deploymentId);
        await WriteAuditAsync("gateway.consumer.deleted", id, actor, cancellationToken);
    }

    internal async Task<GatewayConsumer> FindAsync(Guid id, CancellationToken cancellationToken)
        => await db.GatewayConsumers
               .Include(x => x.ConsumerGroup)
               .Include(x => x.Credentials)
               .FirstOrDefaultAsync(
                   x => x.Id == id && x.EnvironmentId == envContext.EnvironmentId,
                   cancellationToken)
           ?? throw BusinessErrorException.NotFound("消费者");

    private async Task<Guid?> ValidateGroupAsync(
        Guid? groupId,
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        if (groupId is null)
        {
            return null;
        }

        var group = await db.GatewayConsumerGroups
                        .FirstOrDefaultAsync(
                            x => x.Id == groupId && x.EnvironmentId == envContext.EnvironmentId,
                            cancellationToken)
                    ?? throw BusinessErrorException.NotFound("消费者组");

        if (group.DeploymentId != deploymentId)
        {
            throw BusinessErrorException.Invalid("invalid_consumer_group", "消费者组不属于该部署。");
        }

        if (!group.Enabled)
        {
            throw BusinessErrorException.Invalid("consumer_group_disabled", "消费者组已停用。");
        }

        return group.Id;
    }

    private static string ValidateUsername(string? value)
    {
        var username = value?.Trim() ?? string.Empty;

        if (username.Length is 0 or > 64
            || username.Any(ch => !char.IsLetterOrDigit(ch) && ch is not ('_' or '-')))
        {
            throw BusinessErrorException.Invalid(
                "invalid_username",
                "消费者 username 只能包含字母、数字、下划线与连字符，最长 64 个字符。");
        }

        return username;
    }

    private static ConsumerResponse ToResponse(CardoDbContext db, GatewayConsumer consumer, int bindingCount)
        => new(
            consumer.Id,
            consumer.DeploymentId,
            consumer.Username,
            consumer.DisplayName,
            consumer.Enabled,
            consumer.ConsumerGroupId,
            consumer.ConsumerGroup?.Name,
            consumer.Credentials.Count(x => x.RevokedAt is null),
            bindingCount,
            consumer.CreatedAt,
            consumer.UpdatedAt,
            RowVersion.Read(db, consumer));

    private Task WriteAuditAsync(
        string action,
        Guid targetId,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_consumer",
            targetId.ToString(),
            null,
            actor.IpAddress,
            cancellationToken);
}
