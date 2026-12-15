using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Apisix;

public sealed partial class ApisixAdminClient
{
    /// <summary>分页读取某类资源，只解析 APISIX 的 list 包装。</summary>
    public async Task<IReadOnlyList<ApisixObservedResource>> ListResourcesAsync(
        ApisixConnection connection,
        string kind,
        CancellationToken cancellationToken)
    {
        var result = new List<ApisixObservedResource>();
        var page = 1;

        while (true)
        {
            var path = $"apisix/admin/{ApisixResourceKinds.Path(kind)}?page={page}&page_size={PageSize}";
            var response = await ExecuteAsync(connection, HttpMethod.Get, path, connection.ViewerKey, null, cancellationToken);

            if (response.StatusCode is < 200 or >= 300)
            {
                throw new ApisixException(
                    response.StatusCode,
                    response.StatusCode == 0
                        ? response.TransportError ?? "Admin API 连接失败。"
                        : Summarize(response.Body, response.StatusCode));
            }

            var batch = ParseList(kind, response.Body);
            result.AddRange(batch);

            if (batch.Count < PageSize)
            {
                break;
            }

            page++;
        }

        return result;
    }

    /// <summary>读取插件 schema 全集；subsystem=stream 时返回 stream 插件。</summary>
    public async Task<IReadOnlyList<ApisixPluginSchemaEntry>> GetPluginSchemasAsync(
        ApisixConnection connection,
        string? subsystem,
        CancellationToken cancellationToken)
    {
        var query = string.IsNullOrWhiteSpace(subsystem)
            ? "?all=true"
            : $"?all=true&subsystem={Uri.EscapeDataString(subsystem)}";
        var response = await ExecuteAsync(
            connection,
            HttpMethod.Get,
            "apisix/admin/plugins" + query,
            connection.ViewerKey,
            null,
            cancellationToken);

        if (response.StatusCode is < 200 or >= 300)
        {
            throw new ApisixException(
                response.StatusCode,
                response.StatusCode == 0
                    ? response.TransportError ?? "Admin API 连接失败。"
                    : Summarize(response.Body, response.StatusCode));
        }

        if (JsonNode.Parse(response.Body) is not JsonObject root)
        {
            return [];
        }

        var result = new List<ApisixPluginSchemaEntry>(root.Count);

        foreach (var pair in root)
        {
            if (pair.Value is not JsonObject entry)
            {
                continue;
            }

            var schema = entry["schema"] as JsonObject ?? entry;
            var metadataSchema = entry["metadata_schema"] as JsonObject;
            result.Add(new ApisixPluginSchemaEntry(
                pair.Key,
                (JsonObject)schema.DeepClone(),
                metadataSchema is null ? null : (JsonObject)metadataSchema.DeepClone()));
        }

        return result;
    }

    /// <summary>读取插件的消费者凭据 schema；插件不支持消费者凭据时返回 null。</summary>
    public async Task<JsonObject?> GetConsumerSchemaAsync(
        ApisixConnection connection,
        string plugin,
        CancellationToken cancellationToken)
    {
        var response = await ExecuteAsync(
            connection,
            HttpMethod.Get,
            $"apisix/admin/plugins/{Uri.EscapeDataString(plugin)}?schema_type=consumer",
            connection.ViewerKey,
            null,
            cancellationToken);

        if (response.StatusCode is < 200 or >= 300 || string.IsNullOrWhiteSpace(response.Body))
        {
            return null;
        }

        if (JsonNode.Parse(response.Body) is not JsonObject root)
        {
            return null;
        }

        return root["consumer_schema"] as JsonObject
               ?? root["schema"] as JsonObject
               ?? (root["properties"] is not null ? root : null);
    }

    /// <summary>读取某个消费者的凭据列表；与前缀一致按页循环，避免 >100 条静默丢失。</summary>
    public async Task<IReadOnlyList<ApisixObservedResource>> ListCredentialsAsync(
        ApisixConnection connection,
        string username,
        CancellationToken cancellationToken)
    {
        var result = new List<ApisixObservedResource>();
        var page = 1;

        while (true)
        {
            var path = $"apisix/admin/consumers/{Uri.EscapeDataString(username)}/credentials"
                       + $"?page={page}&page_size={PageSize}";
            var response = await ExecuteAsync(connection, HttpMethod.Get, path, connection.ViewerKey, null, cancellationToken);

            if (response.StatusCode is < 200 or >= 300)
            {
                throw new ApisixException(
                    response.StatusCode,
                    response.StatusCode == 0
                        ? response.TransportError ?? "Admin API 连接失败。"
                        : Summarize(response.Body, response.StatusCode));
            }

            var batch = ParseList(ApisixResourceKinds.Credential, response.Body);
            result.AddRange(batch);

            if (batch.Count < PageSize)
            {
                break;
            }

            page++;
        }

        return result;
    }
}
