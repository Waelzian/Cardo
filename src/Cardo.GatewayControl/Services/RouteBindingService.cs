using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Models;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>api_key 路由的消费者/消费者组绑定：校验目标、替换行与组装响应。</summary>
public sealed class RouteBindingService(CardoDbContext db)
{
    public async Task ReplaceAsync(
        GatewayRoute route,
        ConsumerBindingSpec? binding,
        CancellationToken cancellationToken)
    {
        db.GatewayRouteConsumerBindings.RemoveRange(route.ConsumerBindings);
        route.ConsumerBindings.Clear();

        if (binding is null)
        {
            return;
        }

        if (binding.Mode == RouteBindingModes.Consumer)
        {
            var consumers = await db.GatewayConsumers
                .Where(x => binding.ConsumerIds.Contains(x.Id))
                .ToListAsync(cancellationToken);

            foreach (var id in binding.ConsumerIds)
            {
                var consumer = consumers.FirstOrDefault(x => x.Id == id)
                               ?? throw BusinessErrorException.NotFound("消费者");

                if (consumer.DeploymentId != route.DeploymentId || !consumer.Enabled)
                {
                    throw BusinessErrorException.Invalid(
                        "invalid_consumer_binding",
                        $"消费者 {consumer.DisplayName} 不属于该部署或已停用。");
                }

                AddBinding(route, new GatewayRouteConsumerBinding
                {
                    Id = Guid.CreateVersion7(),
                    RouteId = route.Id,
                    ConsumerId = consumer.Id,
                });
            }

            return;
        }

        if (binding.ConsumerGroupId is not { } groupId)
        {
            throw BusinessErrorException.Invalid(
                "invalid_consumer_binding",
                "按消费者组绑定时必须提供消费者组 ID。");
        }

        var group = await db.GatewayConsumerGroups
                        .FirstOrDefaultAsync(x => x.Id == groupId, cancellationToken)
                    ?? throw BusinessErrorException.NotFound("消费者组");

        if (group.DeploymentId != route.DeploymentId || !group.Enabled)
        {
            throw BusinessErrorException.Invalid(
                "invalid_consumer_group_binding",
                $"消费者组 {group.Name} 不属于该部署或已停用。");
        }

        AddBinding(route, new GatewayRouteConsumerBinding
        {
            Id = Guid.CreateVersion7(),
            RouteId = route.Id,
            ConsumerGroupId = group.Id,
        });
    }

    /// <summary>
    /// 显式走 DbSet.Add：只放进导航集合时 EF 可能把带主键的新实体标成 Modified，
    /// 保存时报并发冲突（按新 ID 更新 0 行）。导航同步保留，供同请求内读取。
    /// </summary>
    private void AddBinding(GatewayRoute route, GatewayRouteConsumerBinding binding)
    {
        db.GatewayRouteConsumerBindings.Add(binding);
        route.ConsumerBindings.Add(binding);
    }

    public static ConsumerBindingResponse? ToResponse(GatewayRoute route)
    {
        var bindings = route.ConsumerBindings.ToList();

        if (bindings.Count == 0)
        {
            return null;
        }

        var consumerIds = bindings
            .Where(x => x.ConsumerId is not null)
            .Select(x => x.ConsumerId!.Value)
            .ToList();

        var groupId = bindings.FirstOrDefault(x => x.ConsumerGroupId is not null)?.ConsumerGroupId;

        return new ConsumerBindingResponse(
            consumerIds,
            groupId?.ToString(),
            consumerIds
                .Select(id => bindings.FirstOrDefault(x => x.ConsumerId == id)?.Consumer?.DisplayName ?? string.Empty)
                .Where(x => x.Length > 0)
                .ToList(),
            bindings.FirstOrDefault(x => x.ConsumerGroupId is not null)?.ConsumerGroup?.Name);
    }
}
