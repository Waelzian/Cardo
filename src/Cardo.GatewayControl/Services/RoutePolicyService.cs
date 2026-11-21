using Cardo.Data.Entities;
using Cardo.GatewayControl.Models;
using Cardo.GatewayControl.Stores;
using Cardo.Shared;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Services;

/// <summary>边缘路由策略登记与校验。M2 的网关编译/发布写入同一张表。</summary>
public sealed class RoutePolicyService(RoutePolicyStore store, IClock clock)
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
        CancellationToken cancellationToken)
    {
        ValidateRouteId(routeId);

        if (!RouteProtections.IsValid(request.Protection))
        {
            throw BusinessErrorException.Invalid(
                "invalid_protection",
                "保护类型只能是 bearer、session 或 public。");
        }

        var scopes = (request.RequiredScopes ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        string? resourceIdentifier = null;

        if (request.Protection == RouteProtections.Bearer)
        {
            if (string.IsNullOrWhiteSpace(request.ResourceIdentifier)
                || !CardoResourceIdentifiers.IsValid(request.ResourceIdentifier.Trim()))
            {
                throw BusinessErrorException.Invalid(
                    "invalid_resource",
                    $"bearer 路由必须指定 {CardoResourceIdentifiers.Prefix}<slug> 格式的资源标识。");
            }

            resourceIdentifier = request.ResourceIdentifier.Trim();
        }
        else
        {
            // 非 bearer 路由不参与令牌兑换，资源与 Scope 没有意义。
            scopes.Clear();
        }

        var policy = new GatewayRoutePolicy
        {
            RouteId = routeId,
            Protection = request.Protection,
            ResourceIdentifier = resourceIdentifier,
            RequiredScopes = ScopeListFormatter.Join(scopes),
            Enabled = request.Enabled,
            UpdatedAt = clock.UtcNow,
        };

        return ToResponse(await store.UpsertAsync(policy, cancellationToken));
    }

    public async Task DeleteAsync(string routeId, CancellationToken cancellationToken)
    {
        if (!await store.DeleteAsync(routeId, cancellationToken))
        {
            throw BusinessErrorException.NotFound("路由策略");
        }
    }

    private static RoutePolicyResponse ToResponse(GatewayRoutePolicy policy)
        => new(
            policy.RouteId,
            policy.Protection,
            policy.ResourceIdentifier,
            policy.RequiredScopes
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            policy.Enabled,
            policy.UpdatedAt);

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

/// <summary>边缘策略的 Scope 序列化，保持与 OIDC scope 字段一致的空格分隔格式。</summary>
internal static class ScopeListFormatter
{
    public static string Join(IReadOnlyList<string> scopes) => string.Join(' ', scopes);
}
