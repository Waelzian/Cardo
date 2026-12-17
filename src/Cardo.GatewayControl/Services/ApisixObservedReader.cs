using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

public sealed record ObservedState(
    string Kind,
    string ResourceId,
    JsonNode Body,
    long? ModifiedIndex);

/// <summary>
/// 读取部署当前受管资源（Viewer key，分页），只保留 managed-by=cardo 的资源。
/// SSL 私钥、凭据 key、插件 encrypt_fields 与原生资源密钥在返回前脱敏为占位符。
/// </summary>
public sealed class ApisixObservedReader(
    IGatewayDataPlane apisix,
    CardoDbContext db,
    ILogger<ApisixObservedReader> logger)
{
    public async Task<Dictionary<string, ObservedState>> ReadAsync(
        ApisixConnection connection,
        Guid deploymentId,
        PluginSchemaSet pluginSchemas,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, ObservedState>(StringComparer.Ordinal);
        var secretPaths = await LoadNativeSecretPathsAsync(deploymentId, cancellationToken);

        await AddListAsync(connection, deploymentId, ApisixResourceKinds.Upstream, SnapshotResourceKinds.Upstream, pluginSchemas, secretPaths, result, cancellationToken);
        await AddListAsync(connection, deploymentId, ApisixResourceKinds.Route, SnapshotResourceKinds.Route, pluginSchemas, secretPaths, result, cancellationToken);
        await AddListAsync(connection, deploymentId, ApisixResourceKinds.StreamRoute, SnapshotResourceKinds.StreamRoute, pluginSchemas, secretPaths, result, cancellationToken, tolerateMissing: true);
        await AddListAsync(connection, deploymentId, ApisixResourceKinds.Ssl, SnapshotResourceKinds.Ssl, pluginSchemas, secretPaths, result, cancellationToken);
        await AddListAsync(connection, deploymentId, ApisixResourceKinds.ConsumerGroup, SnapshotResourceKinds.ConsumerGroup, pluginSchemas, secretPaths, result, cancellationToken);
        await AddListAsync(connection, deploymentId, ApisixResourceKinds.PluginMetadata, SnapshotResourceKinds.PluginMetadata, pluginSchemas, secretPaths, result, cancellationToken, tolerateMissing: true);
        await AddListAsync(connection, deploymentId, ApisixResourceKinds.Service, SnapshotResourceKinds.Service, pluginSchemas, secretPaths, result, cancellationToken);
        await AddListAsync(connection, deploymentId, ApisixResourceKinds.PluginConfig, SnapshotResourceKinds.PluginConfig, pluginSchemas, secretPaths, result, cancellationToken);
        await AddListAsync(connection, deploymentId, ApisixResourceKinds.Proto, SnapshotResourceKinds.Proto, pluginSchemas, secretPaths, result, cancellationToken);
        await AddGlobalRuleAsync(connection, deploymentId, pluginSchemas, secretPaths, result, cancellationToken);
        await AddConsumersAsync(connection, deploymentId, pluginSchemas, secretPaths, result, cancellationToken);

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

    private async Task<Dictionary<string, IReadOnlyList<string>>> LoadNativeSecretPathsAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var rows = await db.GatewayNativeResources
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId)
            .Select(x => new
            {
                x.Kind,
                x.ResourceId,
                Paths = x.Secrets.Select(s => s.FieldPath).ToList(),
            })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(
            x => Key(x.Kind, x.ResourceId),
            x => (IReadOnlyList<string>)x.Paths,
            StringComparer.Ordinal);
    }

    private async Task AddListAsync(
        ApisixConnection connection,
        Guid deploymentId,
        string apiKind,
        string kind,
        PluginSchemaSet pluginSchemas,
        IReadOnlyDictionary<string, IReadOnlyList<string>> secretPaths,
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
                    pluginSchemas.Select(kind == SnapshotResourceKinds.StreamRoute),
                    secretPaths.GetValueOrDefault(Key(kind, resource.ResourceId))),
                resource.ModifiedIndex);
        }
    }

    private async Task AddGlobalRuleAsync(
        ApisixConnection connection,
        Guid deploymentId,
        PluginSchemaSet pluginSchemas,
        IReadOnlyDictionary<string, IReadOnlyList<string>> secretPaths,
        Dictionary<string, ObservedState> result,
        CancellationToken cancellationToken)
    {
        var read = await apisix.GetResourceAsync(
            connection,
            ApisixResourceKinds.GlobalRule,
            deploymentId.ToString(),
            cancellationToken);

        if (!read.Ok)
        {
            if (read.StatusCode == 404)
            {
                return;
            }

            throw new ApisixException(
                read.StatusCode,
                $"读取 global_rule 失败（HTTP {read.StatusCode}）。");
        }

        if (read.Value is null)
        {
            return;
        }

        result[Key(SnapshotResourceKinds.GlobalRule, deploymentId.ToString())] = new ObservedState(
            SnapshotResourceKinds.GlobalRule,
            deploymentId.ToString(),
            ObservedSanitizer.Sanitize(
                SnapshotResourceKinds.GlobalRule,
                read.Value,
                pluginSchemas.Http,
                secretPaths.GetValueOrDefault(Key(SnapshotResourceKinds.GlobalRule, deploymentId.ToString()))),
            read.ModifiedIndex);
    }

    private async Task AddConsumersAsync(
        ApisixConnection connection,
        Guid deploymentId,
        PluginSchemaSet pluginSchemas,
        IReadOnlyDictionary<string, IReadOnlyList<string>> secretPaths,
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
            catch (ApisixException ex)
            {
                // 凭据读取失败不能静默，也不能用部分观测集覆盖已存观测。
                logger.LogWarning(
                    ex,
                    "读取调用方 {Consumer} 的凭据失败（部署 {DeploymentId}，状态 {StatusCode}）。",
                    username,
                    deploymentId,
                    ex.StatusCode);
                throw;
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
