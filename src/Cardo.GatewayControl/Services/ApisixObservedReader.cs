using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Stores;

namespace Cardo.GatewayControl.Services;

public sealed record ObservedState(
    string Kind,
    string ResourceId,
    JsonNode Body,
    long? ModifiedIndex);

/// <summary>
/// 读取部署当前受管资源（Viewer key，分页），只保留 managed-by=cardo 的资源。
/// SSL 私钥、凭据 key 与插件 encrypt_fields 在返回前脱敏为指纹。
/// </summary>
public sealed class ApisixObservedReader(ApisixAdminClient apisix)
{
    public async Task<Dictionary<string, ObservedState>> ReadAsync(
        ApisixConnection connection,
        Guid deploymentId,
        PluginSchemaSet pluginSchemas,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, ObservedState>(StringComparer.Ordinal);

        await AddListAsync(connection, deploymentId, ApisixResourceKinds.Upstream, SnapshotResourceKinds.Upstream, pluginSchemas, result, cancellationToken);
        await AddListAsync(connection, deploymentId, ApisixResourceKinds.Route, SnapshotResourceKinds.Route, pluginSchemas, result, cancellationToken);
        await AddListAsync(connection, deploymentId, ApisixResourceKinds.StreamRoute, SnapshotResourceKinds.StreamRoute, pluginSchemas, result, cancellationToken, tolerateMissing: true);
        await AddListAsync(connection, deploymentId, ApisixResourceKinds.Ssl, SnapshotResourceKinds.Ssl, pluginSchemas, result, cancellationToken);
        await AddListAsync(connection, deploymentId, ApisixResourceKinds.ConsumerGroup, SnapshotResourceKinds.ConsumerGroup, pluginSchemas, result, cancellationToken);
        await AddListAsync(connection, deploymentId, ApisixResourceKinds.PluginMetadata, SnapshotResourceKinds.PluginMetadata, pluginSchemas, result, cancellationToken, tolerateMissing: true);
        await AddGlobalRuleAsync(connection, deploymentId, pluginSchemas, result, cancellationToken);
        await AddConsumersAsync(connection, deploymentId, pluginSchemas, result, cancellationToken);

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

    private async Task AddListAsync(
        ApisixConnection connection,
        Guid deploymentId,
        string apiKind,
        string kind,
        PluginSchemaSet pluginSchemas,
        Dictionary<string, ObservedState> result,
        CancellationToken cancellationToken,
        bool tolerateMissing = false)
    {
        IReadOnlyList<ApisixObservedResource> resources;

        try
        {
            resources = await apisix.ListResourcesAsync(connection, apiKind, cancellationToken);
        }
        catch (ApisixException ex) when (tolerateMissing && ex.StatusCode == 400)
        {
            // stream 模式未启用时 stream_routes 返回 400；预检会单独阻断 L4 发布。
            return;
        }

        foreach (var resource in resources)
        {
            // plugin_metadata 没有 labels，无法按部署过滤；部署即实例，按全量托管。
            if (kind != SnapshotResourceKinds.PluginMetadata && !IsManaged(resource.Value, deploymentId))
            {
                continue;
            }

            result[Key(kind, resource.ResourceId)] = new ObservedState(
                kind,
                resource.ResourceId,
                ObservedSanitizer.Sanitize(
                    kind,
                    resource.Value,
                    pluginSchemas.Select(kind == SnapshotResourceKinds.StreamRoute)),
                resource.ModifiedIndex);
        }
    }

    private async Task AddGlobalRuleAsync(
        ApisixConnection connection,
        Guid deploymentId,
        PluginSchemaSet pluginSchemas,
        Dictionary<string, ObservedState> result,
        CancellationToken cancellationToken)
    {
        var read = await apisix.GetResourceAsync(
            connection,
            ApisixResourceKinds.GlobalRule,
            deploymentId.ToString(),
            cancellationToken);

        if (!read.Ok || read.Value is null)
        {
            return;
        }

        result[Key(SnapshotResourceKinds.GlobalRule, deploymentId.ToString())] = new ObservedState(
            SnapshotResourceKinds.GlobalRule,
            deploymentId.ToString(),
            ObservedSanitizer.Sanitize(SnapshotResourceKinds.GlobalRule, read.Value, pluginSchemas.Http),
            read.ModifiedIndex);
    }

    private async Task AddConsumersAsync(
        ApisixConnection connection,
        Guid deploymentId,
        PluginSchemaSet pluginSchemas,
        Dictionary<string, ObservedState> result,
        CancellationToken cancellationToken)
    {
        var consumers = await apisix.ListResourcesAsync(
            connection,
            ApisixResourceKinds.Consumer,
            cancellationToken);

        foreach (var consumer in consumers.Where(x => IsManaged(x.Value, deploymentId)))
        {
            var username = consumer.ResourceId;
            result[Key(SnapshotResourceKinds.Consumer, username)] = new ObservedState(
                SnapshotResourceKinds.Consumer,
                username,
                ObservedSanitizer.Sanitize(SnapshotResourceKinds.Consumer, consumer.Value, pluginSchemas.Http),
                consumer.ModifiedIndex);

            IReadOnlyList<ApisixObservedResource> credentials;

            try
            {
                credentials = await apisix.ListCredentialsAsync(connection, username, cancellationToken);
            }
            catch (ApisixException)
            {
                continue;
            }

            foreach (var credential in credentials)
            {
                var resourceId = $"{username}/{credential.ResourceId}";
                result[Key(SnapshotResourceKinds.Credential, resourceId)] = new ObservedState(
                    SnapshotResourceKinds.Credential,
                    resourceId,
                    ObservedSanitizer.Sanitize(SnapshotResourceKinds.Credential, credential.Value, pluginSchemas.Http),
                    credential.ModifiedIndex);
            }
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
