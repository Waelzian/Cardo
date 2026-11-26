using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Apisix;

/// <summary>
/// APISIX Admin API v3 客户端。控制面只通过 Admin API 操作数据面，不直连 etcd；
/// 每次调用显式传入部署连接，Admin key 用于写入、Viewer key 用于只读与对账。
/// </summary>
public sealed class ApisixAdminClient(HttpClient httpClient, IOptions<ApisixOptions> options)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const int PageSize = 100;
    private const int MaxErrorLength = 500;

    /// <summary>本地默认部署探测；M2 起由部署记录的凭据驱动。</summary>
    public Task<ApisixProbeResult> ProbeAsync(CancellationToken cancellationToken)
    {
        var access = options.Value;
        return ProbeAsync(new ApisixConnection(access.AdminUrl, access.AdminKey, access.AdminKey), cancellationToken);
    }

    public Task<ApisixProbeResult> ProbeAsync(
        ApisixConnection connection,
        CancellationToken cancellationToken)
        => ProbeKeyAsync(connection, connection.AdminKey, cancellationToken);

    /// <summary>用 Viewer key 探测并返回延迟/版本，供健康轮询使用。</summary>
    public Task<ApisixProbeResult> ProbeViewerProbeAsync(
        ApisixConnection connection,
        CancellationToken cancellationToken)
        => ProbeKeyAsync(connection, connection.ViewerKey, cancellationToken);

    private async Task<ApisixProbeResult> ProbeKeyAsync(
        ApisixConnection connection,
        string key,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            using var request = CreateRequest(
                connection,
                HttpMethod.Get,
                "apisix/admin/routes?page=1&page_size=10",
                key);
            using var response = await httpClient.SendAsync(request, cancellationToken);
            stopwatch.Stop();

            var server = response.Headers.TryGetValues("Server", out var values)
                ? string.Join(' ', values)
                : null;

            var version = ParseVersion(server);

            return new ApisixProbeResult(
                response.IsSuccessStatusCode,
                (int)response.StatusCode,
                stopwatch.ElapsedMilliseconds,
                server,
                version,
                response.IsSuccessStatusCode
                    ? null
                    : $"Admin API 返回 {(int)response.StatusCode}。");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            stopwatch.Stop();
            return new ApisixProbeResult(false, null, stopwatch.ElapsedMilliseconds, null, null, ex.Message);
        }
    }

    /// <summary>用 Viewer key 验证只读凭证；发布前必须同时验证两把 key。</summary>
    public async Task<ApisixCallResult> ProbeViewerAsync(
        ApisixConnection connection,
        CancellationToken cancellationToken)
        => await SendAsync(
            connection,
            connection.ViewerKey,
            HttpMethod.Get,
            "apisix/admin/routes?page=1&page_size=10",
            null,
            cancellationToken);

    /// <summary>读取单个资源；404 返回 Ok=false 且 StatusCode=404，由调用方区分不存在与故障。</summary>
    public async Task<ApisixResourceRead> GetResourceAsync(
        ApisixConnection connection,
        string kind,
        string resourceId,
        CancellationToken cancellationToken)
    {
        var path = $"apisix/admin/{ApisixResourceKinds.ResourcePath(kind, resourceId)}";
        using var request = CreateRequest(connection, HttpMethod.Get, path, connection.ViewerKey);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            return new ApisixResourceRead(
                false,
                (int)response.StatusCode,
                null,
                null,
                response.StatusCode == System.Net.HttpStatusCode.NotFound
                    ? null
                    : Summarize(body, (int)response.StatusCode));
        }

        var parsed = ParseSingle(body);
        return new ApisixResourceRead(true, (int)response.StatusCode, parsed.Value, parsed.ModifiedIndex, null);
    }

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
            using var request = CreateRequest(connection, HttpMethod.Get, path, connection.ViewerKey);
            using var response = await httpClient.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw new ApisixException(
                    (int)response.StatusCode,
                    Summarize(body, (int)response.StatusCode));
            }

            var batch = ParseList(kind, body);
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
        using var request = CreateRequest(
            connection,
            HttpMethod.Get,
            "apisix/admin/plugins" + query,
            connection.ViewerKey);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new ApisixException((int)response.StatusCode, Summarize(body, (int)response.StatusCode));
        }

        if (JsonNode.Parse(body) is not JsonObject root)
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

    /// <summary>读取某个消费者的凭据列表。</summary>
    public async Task<IReadOnlyList<ApisixObservedResource>> ListCredentialsAsync(
        ApisixConnection connection,
        string username,
        CancellationToken cancellationToken)
    {
        var path = $"apisix/admin/consumers/{Uri.EscapeDataString(username)}/credentials"
                   + $"?page=1&page_size={PageSize}";
        using var request = CreateRequest(connection, HttpMethod.Get, path, connection.ViewerKey);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new ApisixException(
                (int)response.StatusCode,
                Summarize(body, (int)response.StatusCode));
        }

        return ParseList(ApisixResourceKinds.Credential, body);
    }

    public async Task<ApisixWriteResult> PutResourceAsync(
        ApisixConnection connection,
        string kind,
        string resourceId,
        JsonNode body,
        CancellationToken cancellationToken)
    {
        var path = $"apisix/admin/{ApisixResourceKinds.ResourcePath(kind, resourceId)}";
        using var request = CreateRequest(connection, HttpMethod.Put, path, connection.AdminKey);
        request.Content = new StringContent(body.ToJsonString(JsonOptions), Encoding.UTF8, "application/json");

        using var response = await httpClient.SendAsync(request, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            return new ApisixWriteResult(
                false,
                (int)response.StatusCode,
                Summarize(text, (int)response.StatusCode),
                null);
        }

        return new ApisixWriteResult(
            true,
            (int)response.StatusCode,
            null,
            TryReadIndex(text, "modifiedIndex"));
    }

    public async Task<ApisixWriteResult> DeleteResourceAsync(
        ApisixConnection connection,
        string kind,
        string resourceId,
        CancellationToken cancellationToken)
    {
        var path = $"apisix/admin/{ApisixResourceKinds.ResourcePath(kind, resourceId)}";
        using var request = CreateRequest(connection, HttpMethod.Delete, path, connection.AdminKey);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);

        // 404 视为已不存在，补偿与删除多余资源都可幂等重试。
        var ok = response.IsSuccessStatusCode
                 || response.StatusCode == System.Net.HttpStatusCode.NotFound;

        return new ApisixWriteResult(
            ok,
            (int)response.StatusCode,
            ok ? null : Summarize(text, (int)response.StatusCode),
            null);
    }

    public async Task<IReadOnlyList<string>> ListPluginsAsync(
        ApisixConnection connection,
        CancellationToken cancellationToken,
        string? subsystem = null)
    {
        var query = string.IsNullOrWhiteSpace(subsystem)
            ? string.Empty
            : $"?subsystem={Uri.EscapeDataString(subsystem)}";
        using var request = CreateRequest(
            connection,
            HttpMethod.Get,
            "apisix/admin/plugins/list" + query,
            connection.ViewerKey);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new ApisixException((int)response.StatusCode, Summarize(body, (int)response.StatusCode));
        }

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        if (root.ValueKind == JsonValueKind.Array)
        {
            return root.EnumerateArray()
                .Where(x => x.ValueKind == JsonValueKind.String)
                .Select(x => x.GetString()!)
                .ToList();
        }

        if (root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("plugins", out var plugins)
            && plugins.ValueKind == JsonValueKind.Array)
        {
            return plugins.EnumerateArray()
                .Where(x => x.ValueKind == JsonValueKind.String)
                .Select(x => x.GetString()!)
                .ToList();
        }

        return [];
    }

    /// <summary>
    /// APISIX 3.x 的资源 schema 校验：POST /apisix/admin/schema/validate/{resource}，
    /// 请求体就是资源本身；2xx 表示通过。
    /// </summary>
    public async Task<ApisixCallResult> ValidateSchemaAsync(
        ApisixConnection connection,
        string kind,
        JsonNode body,
        CancellationToken cancellationToken)
    {
        var path = $"apisix/admin/schema/validate/{ApisixResourceKinds.SchemaName(kind)}";
        using var request = CreateRequest(connection, HttpMethod.Post, path, connection.AdminKey);
        request.Content = new StringContent(body.ToJsonString(JsonOptions), Encoding.UTF8, "application/json");

        using var response = await httpClient.SendAsync(request, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);

        return new ApisixCallResult(
            response.IsSuccessStatusCode,
            (int)response.StatusCode,
            response.IsSuccessStatusCode ? null : Summarize(text, (int)response.StatusCode));
    }

    private async Task<ApisixCallResult> SendAsync(
        ApisixConnection connection,
        string key,
        HttpMethod method,
        string path,
        HttpContent? content,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(connection, method, path, key);
        request.Content = content;

        using var response = await httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        return new ApisixCallResult(
            response.IsSuccessStatusCode,
            (int)response.StatusCode,
            response.IsSuccessStatusCode ? null : Summarize(body, (int)response.StatusCode));
    }

    private static HttpRequestMessage CreateRequest(
        ApisixConnection connection,
        HttpMethod method,
        string relativePath,
        string? key = null)
    {
        if (!Uri.TryCreate(connection.AdminUrl.TrimEnd('/') + "/", UriKind.Absolute, out var baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ApisixException(0, "Admin URL 不是合法的 http/https 地址。");
        }

        var request = new HttpRequestMessage(method, new Uri(baseUri, relativePath.TrimStart('/')));
        var effectiveKey = key ?? connection.AdminKey;

        if (!string.IsNullOrWhiteSpace(effectiveKey))
        {
            request.Headers.TryAddWithoutValidation("X-API-KEY", effectiveKey);
        }

        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    private static (JsonNode? Value, long? ModifiedIndex) ParseSingle(string body)
    {
        var node = JsonNode.Parse(body);
        if (node is not JsonObject root)
        {
            return (node, null);
        }

        var modifiedIndex = ReadLong(root, "modifiedIndex");
        var value = root["value"];
        return (value, modifiedIndex);
    }

    private static List<ApisixObservedResource> ParseList(string kind, string body)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        var results = new List<ApisixObservedResource>();

        if (root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("list", out var list)
            && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                AddItem(kind, item, results);
            }

            return results;
        }

        // 兼容旧版 node 包装：node.nodes 或单个 node。
        if (root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("node", out var nodeElement))
        {
            if (nodeElement.TryGetProperty("nodes", out var nodes) && nodes.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in nodes.EnumerateArray())
                {
                    AddItem(kind, item, results);
                }
            }
            else
            {
                AddItem(kind, nodeElement, results);
            }
        }

        return results;
    }

    private static void AddItem(string kind, JsonElement item, List<ApisixObservedResource> results)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var key = item.TryGetProperty("key", out var keyElement) ? keyElement.GetString() : null;
        var id = key is null ? null : key.Split('/').LastOrDefault();

        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        if (!item.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        long? modifiedIndex = item.TryGetProperty("modifiedIndex", out var modified)
            && modified.TryGetInt64(out var index)
                ? index
                : null;

        var json = JsonNode.Parse(value.GetRawText());
        if (json is not null)
        {
            results.Add(new ApisixObservedResource(kind, id, json, modifiedIndex));
        }
    }

    private static long? TryReadIndex(string body, string property)
    {
        try
        {
            var node = JsonNode.Parse(body);
            return node is JsonObject root ? ReadLong(root, property) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static long? ReadLong(JsonObject root, string property)
    {
        if (root[property] is JsonValue value && value.TryGetValue<long>(out var result))
        {
            return result;
        }

        return null;
    }

    private static string? ParseVersion(string? server)
    {
        if (string.IsNullOrWhiteSpace(server))
        {
            return null;
        }

        var token = server.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return token?.StartsWith("APISIX/", StringComparison.OrdinalIgnoreCase) == true
            ? token["APISIX/".Length..]
            : null;
    }

    private static string Summarize(string body, int statusCode)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return $"Admin API 返回 {statusCode}。";
        }

        var text = body.Trim();
        return text.Length <= MaxErrorLength ? text : text[..MaxErrorLength];
    }
}

/// <summary>Admin API 调用失败。消息已裁剪且不含密钥。</summary>
public sealed class ApisixException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
