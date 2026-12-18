using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;
using Cardo.GatewayControl.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 边缘路由策略的手工登记入口：只允许非受管路由，写前校验资源与 Scope 并写审计。
/// 受管路由的策略由网关编译/发布接管，手工写入一律拒绝。
/// </summary>
public sealed class RoutePolicyService(
    RoutePolicyStore store,
    CardoDbContext db,
    IResourceCatalog catalog,
    IEnvironmentContext envContext,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<IReadOnlyList<RoutePolicyResponse>> ListAsync(CancellationToken cancellationToken)
        => (await store.ListAsync(cancellationToken)).Select(ToResponse).ToList();

    public async Task<RoutePolicyResponse> GetAsync(string routeId, CancellationToken cancellationToken)
    {
        var policy = await store.FindAsync(routeId, cancellationToken)
                     ?? throw BusinessErrorException.NotFound("路由策略");

        return ToResponse(policy);
    }

    public async Task<RoutePolicyResponse> UpsertAsync(
        string routeId,
        RoutePolicyRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        ValidateRouteId(routeId);
        await EnsureNotManagedAsync(routeId, cancellationToken);

        var protection = RouteProtections.Normalize(request.Protection);

        if (!RouteProtections.IsHttpRouteValid(protection) || protection == RouteProtections.Session)
        {
            throw BusinessErrorException.Invalid(
                "invalid_protection",
                "保护类型只能是 bearer、api_key、anonymous 或 native。");
        }

        var methodScopes = (request.MethodScopes ?? new Dictionary<string, IReadOnlyList<string>>())
            .Where(x => !string.IsNullOrWhiteSpace(x.Key))
            .ToDictionary(
                x => x.Key.Trim().ToUpperInvariant(),
                x => (IReadOnlyList<string>)x.Value
                    .Where(scope => !string.IsNullOrWhiteSpace(scope))
                    .Select(scope => scope.Trim())
                    .Distinct(StringComparer.Ordinal)
                    .ToList(),
                StringComparer.Ordinal);

        string? resourceIdentifier = null;

        if (protection == RouteProtections.Bearer)
        {
            if (string.IsNullOrWhiteSpace(request.ResourceIdentifier)
                || !CardoResourceIdentifiers.IsValid(request.ResourceIdentifier.Trim()))
            {
                throw BusinessErrorException.Invalid(
                    "invalid_resource",
                    $"bearer 路由必须指定 {CardoResourceIdentifiers.Prefix}<slug> 格式的资源标识。");
            }

            resourceIdentifier = request.ResourceIdentifier.Trim();
            var resource = await catalog.FindAsync(resourceIdentifier, cancellationToken)
                           ?? throw BusinessErrorException.Invalid(
                               "invalid_resource",
                               $"资源 {resourceIdentifier} 不存在。");

            var allowed = resource.Scopes.ToHashSet(StringComparer.Ordinal);
            var invalid = methodScopes.Values
                .SelectMany(x => x)
                .FirstOrDefault(scope => !allowed.Contains(scope));

            if (invalid is not null)
            {
                throw BusinessErrorException.Invalid(
                    "scope_not_in_resource",
                    $"Scope {invalid} 不属于资源 {resource.DisplayName}。");
            }

            // 无方法级 Scope 的 bearer 路由用显式 "*" 表示“任意方法只要求认证”。
            if (methodScopes.Count == 0)
            {
                methodScopes["*"] = [];
            }
        }
        else
        {
            // 非 bearer 路由不参与令牌兑换，资源与 Scope 没有意义。
            methodScopes.Clear();
        }

        var policy = new GatewayRoutePolicy
        {
            RouteId = routeId,
            EnvironmentId = envContext.EnvironmentId,
            Protection = protection,
            ResourceIdentifier = resourceIdentifier,
            MethodScopes = Serialize(methodScopes),
            Enabled = request.Enabled,
            UpdatedAt = clock.UtcNow,
        };

        var saved = await store.UpsertAsync(policy, cancellationToken);
        await audit.WriteAsync(
            "gateway.route_policy.upserted",
            actor.Id,
            actor.Name,
            "gateway_route",
            routeId,
            JsonSerializer.Serialize(new { protection = policy.Protection, enabled = policy.Enabled }),
            actor.IpAddress,
            cancellationToken);

        return ToResponse(saved);
    }

    public async Task DeleteAsync(
        string routeId,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await EnsureNotManagedAsync(routeId, cancellationToken);

        if (!await store.DeleteAsync(routeId, cancellationToken))
        {
            throw BusinessErrorException.NotFound("路由策略");
        }

        await audit.WriteAsync(
            "gateway.route_policy.deleted",
            actor.Id,
            actor.Name,
            "gateway_route",
            routeId,
            null,
            actor.IpAddress,
            cancellationToken);
    }

    private async Task EnsureNotManagedAsync(string routeId, CancellationToken cancellationToken)
    {
        if (Guid.TryParse(routeId, out var id)
            && await db.GatewayRoutes.AnyAsync(x => x.Id == id, cancellationToken))
        {
            throw BusinessErrorException.Conflict(
                "managed_route",
                "该路由由网关发布管理，策略只能通过发布流程更新。");
        }
    }

    private static RoutePolicyResponse ToResponse(GatewayRoutePolicy policy)
        => new(
            policy.RouteId,
            policy.Protection,
            policy.ResourceIdentifier,
            Parse(policy.MethodScopes),
            policy.Enabled,
            policy.UpdatedAt);

    internal static IReadOnlyDictionary<string, IReadOnlyList<string>> Parse(string json)
    {
        try
        {
            return (JsonNode.Parse(json) as JsonObject ?? [])
                .ToDictionary(
                    x => x.Key.ToUpperInvariant(),
                    x => (IReadOnlyList<string>)((x.Value as JsonArray)?
                        .Select(item => item?.GetValue<string>())
                        .Where(item => !string.IsNullOrWhiteSpace(item))
                        .Select(item => item!)
                        .ToList() ?? []),
                    StringComparer.Ordinal);
        }
        catch (System.Text.Json.JsonException)
        {
            return new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        }
    }

    internal static string Serialize(IReadOnlyDictionary<string, IReadOnlyList<string>> scopes)
        => JsonSerializer.Serialize(
            scopes.ToDictionary(x => x.Key, x => x.Value.ToList(), StringComparer.Ordinal));

    private static void ValidateRouteId(string routeId)
    {
        if (string.IsNullOrWhiteSpace(routeId)
            || routeId.Length > 128
            || routeId.Any(ch => !char.IsLetterOrDigit(ch) && ch is not ('.' or '_' or '-')))
        {
            throw BusinessErrorException.Invalid(
                "invalid_route_id",
                "路由 ID 只能包含字母、数字、点、下划线与连字符，最长 128 个字符。");
        }
    }
}
