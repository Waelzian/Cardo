using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Apisix;

public sealed record ApisixProbeResult(
    bool Reachable,
    int? StatusCode,
    long LatencyMs,
    string? Server,
    string? Error);

/// <summary>
/// APISIX Admin API v3 的最小客户端。控制面只通过 Admin API 操作数据面，
/// 不直连 etcd。M2 会在其上实现资源级 apply、对账与漂移检测。
/// </summary>
public sealed class ApisixAdminClient(HttpClient httpClient, IOptions<ApisixOptions> options)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ApisixOptions access = options.Value;

    public async Task<ApisixProbeResult> ProbeAsync(CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            // APISIX Admin API 的 page_size 下限是 10。
            using var request = CreateRequest(HttpMethod.Get, "apisix/admin/routes?page=1&page_size=10");
            using var response = await httpClient.SendAsync(request, cancellationToken);
            stopwatch.Stop();

            var server = response.Headers.TryGetValues("Server", out var values)
                ? string.Join(' ', values)
                : null;

            return new ApisixProbeResult(
                response.IsSuccessStatusCode,
                (int)response.StatusCode,
                stopwatch.ElapsedMilliseconds,
                server,
                response.IsSuccessStatusCode
                    ? null
                    : $"Admin API 返回 {(int)response.StatusCode}。");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            stopwatch.Stop();
            return new ApisixProbeResult(false, null, stopwatch.ElapsedMilliseconds, null, ex.Message);
        }
    }

    /// <summary>读取资源集合；M2 的对账会按类型分页拉取。</summary>
    public async Task<JsonDocument> GetAsync(string resource, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Get, resource);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);
    }

    /// <summary>按稳定 ID 覆盖写入。APISIX 的 Admin API 以 PUT 做幂等更新。</summary>
    public async Task<JsonDocument> PutAsync<T>(
        string resource,
        T body,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Put, resource);
        request.Content = JsonContent.Create(body, options: JsonOptions);

        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);
    }

    public async Task DeleteAsync(string resource, CancellationToken cancellationToken)
    {
        using var request = CreateRequest(HttpMethod.Delete, resource);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string relativePath)
    {
        var request = new HttpRequestMessage(
            method,
            new Uri(new Uri(access.AdminUrl.TrimEnd('/') + "/"), relativePath.TrimStart('/')));

        if (!string.IsNullOrWhiteSpace(access.AdminKey))
        {
            request.Headers.TryAddWithoutValidation("X-API-KEY", access.AdminKey);
        }

        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }
}
