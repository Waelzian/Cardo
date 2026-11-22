using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Security.Dns;

/// <summary>Cloudflare v4 REST：Token 需要 Zone Read + DNS Write，TXT 显式 ttl=60。</summary>
public sealed class CloudflareDnsProvider(HttpClient httpClient) : IDnsProvider
{
    public string Name => CertificateIssuerProviders.Cloudflare;

    public async Task TestAsync(JsonObject credentials, CancellationToken cancellationToken)
    {
        var endpoint = Endpoint(credentials);
        using var request = CreateRequest(endpoint, credentials, HttpMethod.Get, "zones?per_page=1");
        using var response = await httpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw BusinessErrorException.Invalid(
                "dns_credentials_invalid",
                $"Cloudflare 返回 {(int)response.StatusCode}，请检查 API Token 权限。");
        }
    }

    public async Task<DnsZone> ResolveZoneAsync(
        JsonObject credentials,
        string domain,
        CancellationToken cancellationToken)
    {
        var endpoint = Endpoint(credentials);

        foreach (var suffix in IDnsProvider.DomainSuffixes(domain))
        {
            using var request = CreateRequest(
                endpoint,
                credentials,
                HttpMethod.Get,
                $"zones?name={Uri.EscapeDataString(suffix)}");
            using var response = await httpClient.SendAsync(request, cancellationToken);

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                throw BusinessErrorException.Invalid(
                    "dns_zone_forbidden",
                    "Cloudflare Token 无权读取 Zone，请确认 Zone Read 权限与 zone 范围。");
            }

            if (!response.IsSuccessStatusCode)
            {
                continue;
            }

            var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var zone = body?["result"] is JsonArray array
                ? array.OfType<JsonObject>().FirstOrDefault()
                : null;

            if (zone?["id"]?.GetValue<string>() is { } id
                && zone["name"]?.GetValue<string>() is { } name)
            {
                return new DnsZone(name, id);
            }
        }

        throw BusinessErrorException.Invalid("dns_zone_not_found", $"Cloudflare 中找不到 {domain} 所属 Zone。");
    }

    public async Task<IReadOnlyList<DnsTxtRecord>> ListTxtAsync(
        JsonObject credentials,
        DnsZone zone,
        string relativeName,
        CancellationToken cancellationToken)
    {
        var name = FullName(zone, relativeName);
        using var request = CreateRequest(
            Endpoint(credentials),
            credentials,
            HttpMethod.Get,
            $"zones/{zone.Id}/dns_records?type=TXT&name={Uri.EscapeDataString(name)}&per_page=100");
        using var response = await httpClient.SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);

        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken));

        return (body?["result"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Select(x => new DnsTxtRecord(
                x["id"]?.GetValue<string>() ?? string.Empty,
                x["name"]?.GetValue<string>() ?? string.Empty,
                x["content"]?.GetValue<string>() ?? string.Empty))
            .Where(x => x.Id.Length > 0)
            .ToList();
    }

    public async Task<DnsTxtRecord> CreateTxtAsync(
        JsonObject credentials,
        DnsZone zone,
        string relativeName,
        string value,
        CancellationToken cancellationToken)
    {
        var name = FullName(zone, relativeName);
        using var request = CreateRequest(
            Endpoint(credentials),
            credentials,
            HttpMethod.Post,
            $"zones/{zone.Id}/dns_records");
        request.Content = JsonContent.Create(new
        {
            type = "TXT",
            name,
            content = value,
            ttl = 60,
            proxied = false,
        });

        using var response = await httpClient.SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var result = body?["result"] as JsonObject;

        return new DnsTxtRecord(
            result?["id"]?.GetValue<string>()
            ?? throw BusinessErrorException.Conflict("dns_record_failed", "Cloudflare 未返回记录 ID。"),
            result["name"]?.GetValue<string>() ?? name,
            result["content"]?.GetValue<string>() ?? value);
    }

    public async Task DeleteAsync(
        JsonObject credentials,
        DnsZone zone,
        string recordId,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(
            Endpoint(credentials),
            credentials,
            HttpMethod.Delete,
            $"zones/{zone.Id}/dns_records/{Uri.EscapeDataString(recordId)}");
        using var response = await httpClient.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound)
        {
            await EnsureSuccessAsync(response, cancellationToken);
        }
    }

    private static string Endpoint(JsonObject credentials)
        => credentials["endpoint"]?.GetValue<string>()?.TrimEnd('/')
           ?? "https://api.cloudflare.com/client/v4";

    private static string FullName(DnsZone zone, string relativeName)
        => relativeName.Length == 0 ? zone.Name : $"{relativeName}.{zone.Name}";

    private static HttpRequestMessage CreateRequest(
        string endpoint,
        JsonObject credentials,
        HttpMethod method,
        string path)
    {
        var token = credentials["apiToken"]?.GetValue<string>();

        if (string.IsNullOrWhiteSpace(token))
        {
            throw BusinessErrorException.Invalid("dns_credentials_missing", "Cloudflare 凭据缺少 apiToken。");
        }

        var request = new HttpRequestMessage(method, $"{endpoint}/{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    private static async Task EnsureSuccessAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        var message = text.Length <= 500 ? text : text[..500];
        throw BusinessErrorException.Conflict(
            "dns_provider_error",
            $"Cloudflare 返回 {(int)response.StatusCode}：{message}");
    }
}
