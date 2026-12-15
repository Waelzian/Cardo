using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Apisix;

/// <summary>
/// APISIX Admin API v3 客户端。控制面只通过 Admin API 操作数据面，不直连 etcd；
/// 每次调用显式传入部署连接，Admin key 用于写入、Viewer key 用于只读与对账。
/// 超时从 <see cref="IOptionsMonitor{TOptions}"/> 每次读取，配置热更新立即生效。
/// </summary>
public sealed class ApisixAdminClient(HttpClient httpClient, IOptionsMonitor<ApisixOptions> options)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const int PageSize = 100;
    private const int MaxErrorLength = 2000;
    private const int MaxRetries = 2;
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(750)];

    /// <summary>本地默认部署探测；M2 起由部署记录的凭据驱动。</summary>
    public Task<ApisixProbeResult> ProbeAsync(CancellationToken cancellationToken)
    {
        var access = options.CurrentValue;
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
        using var timeout = CreateTimeoutSource(cancellationToken);

        try
        {
            using var request = CreateRequest(
                connection,
                HttpMethod.Get,
                "apisix/admin/routes?page=1&page_size=10",
                key);
            using var response = await httpClient.SendAsync(request, timeout?.Token ?? cancellationToken);
            stopwatch.Stop();

            var server = response.Headers.TryGetValues("Server", out var values)
                ? string.Join(' ', values)
                : null;

            var version = ParseVersion(server);
            var status = (int)response.StatusCode;
            var errorKind = response.IsSuccessStatusCode
                ? ApisixProbeErrorKind.None
                : response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                    ? ApisixProbeErrorKind.Unauthorized
                    : ApisixProbeErrorKind.ServerError;

            return new ApisixProbeResult(
                response.IsSuccessStatusCode,
                status,
                stopwatch.ElapsedMilliseconds,
                server,
                version,
                response.IsSuccessStatusCode ? null : $"Admin API 返回 {status}。",
                errorKind);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            stopwatch.Stop();
            return new ApisixProbeResult(
                false,
                null,
                stopwatch.ElapsedMilliseconds,
                null,
                null,
                "Admin API 请求超时。",
                ApisixProbeErrorKind.Timeout);
        }
        catch (HttpRequestException ex)
        {
            stopwatch.Stop();
            return new ApisixProbeResult(
                false,
                null,
                stopwatch.ElapsedMilliseconds,
                null,
                null,
                ex.Message,
                ApisixProbeErrorKind.Unreachable);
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
        var response = await ExecuteAsync(connection, HttpMethod.Get, path, connection.ViewerKey, null, cancellationToken);

        if (response.StatusCode == 0)
        {
            throw new ApisixException(0, response.TransportError ?? "Admin API 连接失败。");
        }

        if (response.StatusCode is < 200 or >= 300)
        {
            return new ApisixResourceRead(
                false,
                response.StatusCode,
                null,
                null,
                response.StatusCode == 404 ? null : Summarize(response.Body, response.StatusCode));
        }

        var parsed = ParseSingle(response.Body);
        return new ApisixResourceRead(true, response.StatusCode, parsed.Value, parsed.ModifiedIndex, null);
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

    public async Task<ApisixWriteResult> PutResourceAsync(
        ApisixConnection connection,
        string kind,
        string resourceId,
        JsonNode body,
        CancellationToken cancellationToken)
    {
        var path = $"apisix/admin/{ApisixResourceKinds.ResourcePath(kind, resourceId)}";
        var response = await ExecuteAsync(
            connection,
            HttpMethod.Put,
            path,
            connection.AdminKey,
            () => new StringContent(body.ToJsonString(JsonOptions), Encoding.UTF8, "application/json"),
            cancellationToken);

        if (response.StatusCode is >= 200 and < 300)
        {
            return new ApisixWriteResult(true, response.StatusCode, null, TryReadIndex(response.Body, "modifiedIndex"));
        }

        return new ApisixWriteResult(
            false,
            response.StatusCode,
            response.StatusCode == 0
                ? response.TransportError ?? "Admin API 连接失败。"
                : Summarize(response.Body, response.StatusCode),
            null,
            ClassifyOutcome(response.StatusCode));
    }

    public async Task<ApisixWriteResult> DeleteResourceAsync(
        ApisixConnection connection,
        string kind,
        string resourceId,
        CancellationToken cancellationToken)
    {
        var path = $"apisix/admin/{ApisixResourceKinds.ResourcePath(kind, resourceId)}";
        var response = await ExecuteAsync(connection, HttpMethod.Delete, path, connection.AdminKey, null, cancellationToken);

        // 404 视为已不存在，补偿与删除多余资源都可幂等重试。
        var ok = response.StatusCode is >= 200 and < 300 or 404;

        return new ApisixWriteResult(
            ok,
            response.StatusCode,
            ok
                ? null
                : response.StatusCode == 0
                    ? response.TransportError ?? "Admin API 连接失败。"
                    : Summarize(response.Body, response.StatusCode),
            null,
            ok ? ApisixWriteOutcome.Ok : ClassifyOutcome(response.StatusCode));
    }

    public async Task<IReadOnlyList<string>> ListPluginsAsync(
        ApisixConnection connection,
        CancellationToken cancellationToken,
        string? subsystem = null)
    {
        var query = string.IsNullOrWhiteSpace(subsystem)
            ? string.Empty
            : $"?subsystem={Uri.EscapeDataString(subsystem)}";
        var response = await ExecuteAsync(
            connection,
            HttpMethod.Get,
            "apisix/admin/plugins/list" + query,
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

        using var document = JsonDocument.Parse(response.Body);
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
        return await SendAsync(
            connection,
            connection.AdminKey,
            HttpMethod.Post,
            path,
            () => new StringContent(body.ToJsonString(JsonOptions), Encoding.UTF8, "application/json"),
            cancellationToken);
    }

    private async Task<ApisixCallResult> SendAsync(
        ApisixConnection connection,
        string key,
        HttpMethod method,
        string path,
        Func<HttpContent>? contentFactory,
        CancellationToken cancellationToken)
    {
        var response = await ExecuteAsync(connection, method, path, key, contentFactory, cancellationToken);

        return new ApisixCallResult(
            response.StatusCode is >= 200 and < 300,
            response.StatusCode,
            response.StatusCode is >= 200 and < 300
                ? null
                : response.StatusCode == 0
                    ? response.TransportError ?? "Admin API 连接失败。"
                    : Summarize(response.Body, response.StatusCode));
    }

    private sealed record RawResponse(int StatusCode, string Body, string? TransportError);

    /// <summary>
    /// 幂等调用统一走这里：408/429/5xx 与连接中断重试 2 次；调用方取消不重试。
    /// 每次重试重建请求与内容，结果未知时 StatusCode=0。
    /// </summary>
    private async Task<RawResponse> ExecuteAsync(
        ApisixConnection connection,
        HttpMethod method,
        string path,
        string? key,
        Func<HttpContent>? contentFactory,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var timeout = CreateTimeoutSource(cancellationToken);

            try
            {
                using var request = CreateRequest(connection, method, path, key);
                if (contentFactory is not null)
                {
                    request.Content = contentFactory();
                }

                using var response = await httpClient.SendAsync(request, timeout?.Token ?? cancellationToken);
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                var status = (int)response.StatusCode;

                if (attempt < MaxRetries && IsTransient(status))
                {
                    await Task.Delay(RetryDelays[attempt], cancellationToken);
                    continue;
                }

                return new RawResponse(status, body, null);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
            {
                if (attempt >= MaxRetries)
                {
                    return new RawResponse(
                        0,
                        string.Empty,
                        ex is OperationCanceledException ? "Admin API 请求超时。" : ex.Message);
                }

                await Task.Delay(RetryDelays[attempt], cancellationToken);
            }
        }
    }

    /// <summary>每次请求按当前配置创建超时；HttpClient 自身不设超时，便于热更新。</summary>
    private CancellationTokenSource? CreateTimeoutSource(CancellationToken cancellationToken)
    {
        var timeout = options.CurrentValue.Timeout;

        if (timeout <= TimeSpan.Zero || timeout == Timeout.InfiniteTimeSpan)
        {
            return null;
        }

        var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        source.CancelAfter(timeout);
        return source;
    }

    private static bool IsTransient(int statusCode)
        => statusCode is 408 or 429 or >= 500;

    private static ApisixWriteOutcome ClassifyOutcome(int statusCode)
        => statusCode is >= 400 and < 500 and not 408 and not 429
            ? ApisixWriteOutcome.Rejected
            : ApisixWriteOutcome.Unknown;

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
            if (effectiveKey.Any(char.IsControl))
            {
                throw new ApisixException(0, "Admin API 密钥包含非法控制字符。");
            }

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
