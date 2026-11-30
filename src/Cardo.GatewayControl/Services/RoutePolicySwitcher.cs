using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 部署收敛后在本地事务内按 deployment_id 替换 route_policies，
/// 其他部署与不相干的手工应急行不受影响；IdentityEdge 契约不变。
/// </summary>
public sealed class RoutePolicySwitcher(CardoDbContext db, IClock clock)
{
    public async Task SwitchAsync(
        Guid deploymentId,
        string routePoliciesJson,
        CancellationToken cancellationToken)
    {
        var policies = Parse(routePoliciesJson);
        var routeIds = policies
            .Select(x => x.RouteId)
            .ToList();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.GatewayRoutePolicies
            .Where(x => x.DeploymentId == deploymentId || routeIds.Contains(x.RouteId))
            .ExecuteDeleteAsync(cancellationToken);

        var now = clock.UtcNow;

        foreach (var policy in policies)
        {
            db.GatewayRoutePolicies.Add(new GatewayRoutePolicy
            {
                RouteId = policy.RouteId,
                DeploymentId = deploymentId,
                Protection = policy.Protection,
                ResourceIdentifier = policy.ResourceIdentifier,
                MethodScopes = policy.MethodScopes,
                Enabled = true,
                UpdatedAt = now,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static List<PolicyRow> Parse(string json)
    {
        try
        {
            var node = JsonNode.Parse(json) as JsonArray ?? [];
            var result = new List<PolicyRow>();

            foreach (var item in node.OfType<JsonObject>())
            {
                var routeId = item["routeId"]?.GetValue<string>();
                var protection = RouteProtections.Normalize(item["protection"]?.GetValue<string>());

                if (string.IsNullOrWhiteSpace(routeId) || string.IsNullOrWhiteSpace(protection))
                {
                    continue;
                }

                var methodScopes = new JsonObject();

                if (item["methodScopes"] is JsonObject scopes)
                {
                    foreach (var pair in scopes)
                    {
                        var values = (pair.Value as JsonArray)?
                            .Select(x => x?.GetValue<string>())
                            .Where(x => !string.IsNullOrWhiteSpace(x))
                            .Select(x => x!)
                            .ToList() ?? [];

                        methodScopes[pair.Key] = new JsonArray(values.Select(x => (JsonNode?)x).ToArray());
                    }
                }

                result.Add(new PolicyRow(
                    routeId,
                    protection,
                    item["resourceIdentifier"]?.GetValue<string>(),
                    methodScopes.ToJsonString()));
            }

            return result;
        }
        catch (JsonException)
        {
            throw BusinessErrorException.Conflict("invalid_snapshot", "快照中的策略集合无法解析。");
        }
    }

    private sealed record PolicyRow(
        string RouteId,
        string Protection,
        string? ResourceIdentifier,
        string MethodScopes);
}
