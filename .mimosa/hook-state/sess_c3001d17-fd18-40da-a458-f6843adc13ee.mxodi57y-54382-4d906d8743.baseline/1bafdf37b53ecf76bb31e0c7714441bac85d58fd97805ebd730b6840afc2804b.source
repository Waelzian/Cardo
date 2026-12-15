using System.Net.Http.Json;
using Cardo.ServerControl.Infrastructure;

namespace Cardo.ServerControl.Services;

/// <summary>告警 webhook 发送；不跟随重定向、10 秒超时，并在发送前拒绝本机/链路本地目标。</summary>
public sealed class AlertWebhookClient(HttpClient http)
{
    public async Task SendAsync(string url, object payload, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("Webhook 地址不合法。");
        }

        await WebhookTargetPolicy.EnsureAllowedAsync(uri, cancellationToken);

        using var response = await http.PostAsJsonAsync(uri, payload, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Webhook 返回 HTTP {(int)response.StatusCode}。");
        }
    }
}
