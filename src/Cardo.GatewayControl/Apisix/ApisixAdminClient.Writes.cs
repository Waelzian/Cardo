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
}
