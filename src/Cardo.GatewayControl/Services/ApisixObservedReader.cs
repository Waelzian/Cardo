using System.Text.Json.Nodes;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;

namespace Cardo.GatewayControl.Services;

public sealed record ObservedState(
    string Kind,
    string ResourceId,
    JsonNode Body,
    long? ModifiedIndex);

/// <summary>读取部署当前受管资源（Viewer key，分页），只保留 managed-by=cardo 的资源。</summary>
public sealed class ApisixObservedReader(ApisixAdminClient apisix)
{
    public async Task<Dictionary<string, ObservedState>> ReadAsync(
        ApisixConnection connection,
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, ObservedState>(StringComparer.Ordinal);

        await AddAsync(connection, deploymentId, ApisixResourceKinds.Upstream, "upstream", result, cancellationToken);
        await AddAsync(connection, deploymentId, ApisixResourceKinds.Route, "route", result, cancellationToken);

        return result;
    }

    public static string Key(string kind, string resourceId) => $"{kind}:{resourceId}";

    public static JsonNode SanitizeBefore(JsonNode body)
    {
        var clone = body.DeepClone();

        if (clone is JsonObject obj)
        {
            obj.Remove("create_time");
            obj.Remove("update_time");
        }

        return clone;
    }

    private async Task AddAsync(
        ApisixConnection connection,
        Guid deploymentId,
        string apiKind,
        string kind,
        Dictionary<string, ObservedState> result,
        CancellationToken cancellationToken)
    {
        var resources = await apisix.ListResourcesAsync(connection, apiKind, cancellationToken);

        foreach (var resource in resources)
        {
            if (!IsManaged(resource.Value, deploymentId))
            {
                continue;
            }

            result[Key(kind, resource.ResourceId)] = new ObservedState(
                kind,
                resource.ResourceId,
                resource.Value,
                resource.ModifiedIndex);
        }
    }

    private static bool IsManaged(JsonNode body, Guid deploymentId)
    {
        if (body["labels"] is not JsonObject labels)
        {
            return false;
        }

        return labels[GatewayLabels.ManagedBy]?.GetValue<string>() == GatewayLabels.ManagedByValue
               && labels[GatewayLabels.Deployment]?.GetValue<string>() == deploymentId.ToString();
    }
}
