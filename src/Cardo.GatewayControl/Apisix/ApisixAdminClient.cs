using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.GatewayControl.Services;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Apisix;

/// <summary>
/// APISIX Admin API v3 客户端。控制面只通过 Admin API 操作数据面，不直连 etcd；
/// 每次调用显式传入部署连接，Admin key 用于写入、Viewer key 用于只读与对账。
/// 超时从 <see cref="IOptionsMonitor{TOptions}"/> 每次读取，配置热更新立即生效。
/// </summary>
public sealed partial class ApisixAdminClient(
    HttpClient httpClient,
    IOptionsMonitor<ApisixOptions> options,
    GatewayAgentRelay relay)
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
        if (GatewayAgentRelayUri.TryParse(connection.AdminUrl, out var agentId))
        {
            var effectiveTimeout = options.CurrentValue.Timeout;
            var relayResponse = await relay.InvokeApisixAdminAsync(
                agentId,
                HttpMethod.Get,
                "apisix/admin/routes?page=1&page_size=10",
                key,
                null,
                effectiveTimeout,
                cancellationToken);
            stopwatch.Stop();

            if (relayResponse.StatusCode == 0)
            {
                var transportError = relayResponse.TransportError ?? "网关代理不可达。";
                var kind = transportError.Contains("超时", StringComparison.Ordinal)
                    ? ApisixProbeErrorKind.Timeout
                    : ApisixProbeErrorKind.Unreachable;
                return new ApisixProbeResult(
                    false,
                    null,
                    stopwatch.ElapsedMilliseconds,
                    null,
                    null,
                    transportError,
                    kind);
            }

            var ok = relayResponse.StatusCode is >= 200 and < 300;
            var relayErrorKind = ok
                ? ApisixProbeErrorKind.None
                : relayResponse.StatusCode is 401 or 403
                    ? ApisixProbeErrorKind.Unauthorized
                    : ApisixProbeErrorKind.ServerError;
            var relayVersion = ParseVersion(relayResponse.ServerHeader);
            return new ApisixProbeResult(
                ok,
                relayResponse.StatusCode,
                stopwatch.ElapsedMilliseconds,
                relayResponse.ServerHeader,
                relayVersion,
                ok ? null : $"Admin API 返回 {relayResponse.StatusCode}。",
                relayErrorKind);
        }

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
}

/// <summary>Admin API 调用失败。消息已裁剪且不含密钥。</summary>
public sealed class ApisixException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
