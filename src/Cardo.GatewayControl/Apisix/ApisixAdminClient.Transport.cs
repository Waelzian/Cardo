using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.GatewayControl.Services;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Apisix;

public sealed partial class ApisixAdminClient
{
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
            if (GatewayAgentRelayUri.TryParse(connection.AdminUrl, out var agentId))
            {
                string? bodyText = null;
                if (contentFactory is not null)
                {
                    using var content = contentFactory();
                    bodyText = await content.ReadAsStringAsync(cancellationToken);
                }

                var effectiveKey = key ?? connection.AdminKey;
                var relayResp = await relay.InvokeApisixAdminAsync(
                    agentId,
                    method,
                    path,
                    effectiveKey,
                    bodyText,
                    options.CurrentValue.Timeout,
                    cancellationToken);

                if (attempt < MaxRetries && (relayResp.StatusCode == 0 || IsTransient(relayResp.StatusCode)))
                {
                    await Task.Delay(RetryDelays[attempt], cancellationToken);
                    continue;
                }

                return new RawResponse(relayResp.StatusCode, relayResp.Body, relayResp.TransportError);
            }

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
}
