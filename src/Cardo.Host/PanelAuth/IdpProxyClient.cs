using System.Net.Http.Headers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Cardo.Host.PanelAuth;

/// <summary>控制面到 IdP 的服务端转发：用户令牌用于身份管理/账户 API，服务令牌用于内部 API。</summary>
public sealed class IdpProxyClient(
    HttpClient http,
    IOptions<IdpConnectionOptions> idpOptions)
{
    private readonly IdpConnectionOptions _options = idpOptions.Value;

    public string Issuer => _options.NormalizedIssuer();

    public async Task<HttpResponseMessage> SendUserAsync(
        HttpMethod method,
        string pathAndQuery,
        string accessToken,
        HttpContent? content,
        HttpRequest source,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(method, pathAndQuery, content, source);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    public async Task<HttpResponseMessage> SendServiceAsync(
        HttpMethod method,
        string pathAndQuery,
        HttpContent? content,
        HttpRequest? source,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(method, pathAndQuery, content, source);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.InternalApiToken);
        return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    private HttpRequestMessage CreateRequest(
        HttpMethod method,
        string pathAndQuery,
        HttpContent? content,
        HttpRequest? source)
    {
        var request = new HttpRequestMessage(method, Issuer + pathAndQuery)
        {
            Content = content,
        };

        if (source is null)
        {
            return request;
        }

        CopyHeader(source, request, "X-Requested-With");
        CopyHeader(source, request, "X-Request-Id");
        CopyHeader(source, request, "Accept-Language");

        if (!string.IsNullOrWhiteSpace(source.Headers.UserAgent.ToString()))
        {
            request.Headers.TryAddWithoutValidation("User-Agent", source.Headers.UserAgent.ToString());
        }

        return request;
    }

    private static void CopyHeader(HttpRequest source, HttpRequestMessage target, string name)
    {
        if (source.Headers.TryGetValue(name, out var values))
        {
            target.Headers.TryAddWithoutValidation(name, values.ToArray());
        }
    }
}
