using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.Platform.Http;
using Cardo.Shared.Abstractions;

namespace Cardo.Certificates.Security.Dns;

/// <summary>通用 DNS Webhook 提供商：向自建或第三方 DNS 服务发送 test / present / cleanup 请求。</summary>
public sealed class WebhookDnsProvider(HttpClient httpClient) : IDnsProvider
{
    public string Name => CertificateIssuerProviders.Webhook;

    public async Task TestAsync(JsonObject credentials, CancellationToken cancellationToken)
    {
        await PostAsync(
            credentials,
            new { action = "test" },
            cancellationToken);
    }

    public Task<DnsZone> ResolveZoneAsync(
        JsonObject credentials,
        string domain,
        CancellationToken cancellationToken)
    {
        var normalized = domain.Trim().TrimEnd('.').ToLowerInvariant();
        if (normalized.StartsWith("*.", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
        }

        return Task.FromResult(new DnsZone(normalized, normalized));
    }

    public Task<IReadOnlyList<DnsTxtRecord>> ListTxtAsync(
        JsonObject credentials,
        DnsZone zone,
        string relativeName,
        CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<DnsTxtRecord>>([]);

    public async Task<DnsTxtRecord> CreateTxtAsync(
        JsonObject credentials,
        DnsZone zone,
        string relativeName,
        string value,
        CancellationToken cancellationToken)
    {
        var fqdn = string.IsNullOrEmpty(relativeName) ? zone.Name : $"{relativeName}.{zone.Name}";
        var responseBody = await PostAsync(
            credentials,
            new
            {
                action = "present",
                domain = fqdn,
                zone = zone.Name,
                relativeName,
                fqdn,
                value,
            },
            cancellationToken);

        var recordId = value;
        if (!string.IsNullOrWhiteSpace(responseBody))
        {
            try
            {
                using var doc = JsonDocument.Parse(responseBody);
                if (doc.RootElement.ValueKind == JsonValueKind.Object
                    && doc.RootElement.TryGetProperty("recordId", out var idProp)
                    && idProp.ValueKind == JsonValueKind.String
                    && !string.IsNullOrWhiteSpace(idProp.GetString()))
                {
                    recordId = idProp.GetString()!;
                }
            }
            catch (JsonException)
            {
                // 无 JSON 响应体时回退使用 TXT 值作为 recordId。
            }
        }

        return new DnsTxtRecord(recordId, relativeName, value);
    }

    public async Task DeleteAsync(
        JsonObject credentials,
        DnsZone zone,
        string recordId,
        CancellationToken cancellationToken)
    {
        await PostAsync(
            credentials,
            new
            {
                action = "cleanup",
                domain = zone.Name,
                zone = zone.Name,
                recordId,
            },
            cancellationToken);
    }

    private async Task<string> PostAsync(
        JsonObject credentials,
        object payload,
        CancellationToken cancellationToken)
    {
        var rawEndpoint = credentials["endpoint"]?.GetValue<string>()?.Trim();
        if (string.IsNullOrWhiteSpace(rawEndpoint) || !Uri.TryCreate(rawEndpoint, UriKind.Absolute, out var uri))
        {
            throw BusinessErrorException.Invalid("invalid_credentials", "DNS Webhook 需要合法的 endpoint URL。");
        }

        await SafeOutboundHttp.EnsureAllowedAsync(uri, cancellationToken);

        using var request = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = JsonContent.Create(payload),
        };
        var token = credentials["token"]?.GetValue<string>()?.Trim();
        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var response = await httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw BusinessErrorException.Conflict(
                "dns_webhook_failed",
                $"DNS Webhook 返回 HTTP {(int)response.StatusCode}：{Truncate(body)}");
        }

        return body;
    }

    private static string Truncate(string value)
        => value.Length <= 200 ? value : value[..200];
}
