using System.Net;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using DnsClient;
using DnsClient.Protocol;

namespace Cardo.Certificates.Security.Dns;

/// <summary>按域名选择 DNS 提供商实现。</summary>
public sealed class DnsProviderResolver(
    CloudflareDnsProvider cloudflare,
    AliyunDnsProvider aliyun,
    DnspodDnsProvider dnspod,
    Route53DnsProvider route53,
    WebhookDnsProvider webhook)
{
    public IDnsProvider Resolve(string provider)
        => provider switch
        {
            CertificateIssuerProviders.Cloudflare => cloudflare,
            CertificateIssuerProviders.Aliyun => aliyun,
            CertificateIssuerProviders.Dnspod => dnspod,
            CertificateIssuerProviders.Route53 => route53,
            CertificateIssuerProviders.Webhook => webhook,
            _ => throw BusinessErrorException.Invalid("invalid_provider", "未知的 DNS 提供商。"),
        };
}

/// <summary>
/// TXT 传播轮询：优先查 Zone 的权威 NS，2 秒指数退避到 10 秒；
/// Cloudflare 默认上限 120 秒，阿里云因 TTL 600 秒由调用方放宽到 10 分钟。
/// </summary>
public sealed class DnsPropagation
{
    public async Task WaitForTxtAsync(
        IDnsProvider provider,
        Data.Entities.CertificateIssuer issuer,
        System.Text.Json.Nodes.JsonObject credentials,
        DnsZone zone,
        string relativeName,
        IReadOnlyCollection<string> expectedValues,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var name = relativeName.Length == 0 ? zone.Name : $"{relativeName}.{zone.Name}";
        var deadline = DateTimeOffset.UtcNow + timeout;
        var delay = TimeSpan.FromSeconds(2);
        var authoritative = await ResolveAuthoritativeServersAsync(zone.Name, cancellationToken);

        while (DateTimeOffset.UtcNow < deadline)
        {
            var values = await QueryTxtAsync(name, authoritative, cancellationToken);

            if (expectedValues.All(values.Contains))
            {
                return;
            }

            await Task.Delay(delay, cancellationToken);
            delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 1.5, 10));
        }

        throw BusinessErrorException.Conflict(
            "dns_propagation_timeout",
            $"TXT 记录 {name} 在 {timeout.TotalMinutes:0.#} 分钟内未传播到权威 NS（提供商 {issuer.Provider}）。");
    }

    private static async Task<IReadOnlyList<IPAddress>> ResolveAuthoritativeServersAsync(
        string zone,
        CancellationToken cancellationToken)
    {
        try
        {
            var lookup = new LookupClient();
            var result = await lookup.QueryAsync(zone, QueryType.NS, cancellationToken: cancellationToken);
            var addresses = new List<IPAddress>();

            foreach (var record in result.Answers.NsRecords())
            {
                var host = record.NSDName.ToString().TrimEnd('.');

                try
                {
                    var address = await lookup.QueryAsync(host, QueryType.A, cancellationToken: cancellationToken);
                    addresses.AddRange(address.Answers.ARecords().Select(x => x.Address));

                    var aaaa = await lookup.QueryAsync(host, QueryType.AAAA, cancellationToken: cancellationToken);
                    addresses.AddRange(aaaa.Answers.AaaaRecords().Select(x => x.Address));
                }
                catch (DnsResponseException)
                {
                    // 单个 NS 解析失败时继续使用其他 NS。
                }
            }

            return addresses.Distinct().ToList();
        }
        catch (DnsResponseException)
        {
            return [];
        }
    }

    private static async Task<HashSet<string>> QueryTxtAsync(
        string name,
        IReadOnlyList<IPAddress> authoritative,
        CancellationToken cancellationToken)
    {
        var values = new HashSet<string>(StringComparer.Ordinal);

        if (authoritative.Count > 0)
        {
            foreach (var address in authoritative)
            {
                try
                {
                    var client = new LookupClient(
                        new LookupClientOptions(address)
                        {
                            UseCache = false,
                            Retries = 0,
                            Timeout = TimeSpan.FromSeconds(3),
                        });
                    var result = await client.QueryAsync(name, QueryType.TXT, cancellationToken: cancellationToken);
                    AddTxt(values, result);
                }
                catch (DnsResponseException)
                {
                    // 换下一个权威 NS。
                }
            }

            if (values.Count > 0)
            {
                return values;
            }
        }

        try
        {
            var fallback = new LookupClient(new LookupClientOptions
            {
                UseCache = false,
                Retries = 1,
                Timeout = TimeSpan.FromSeconds(3),
            });
            AddTxt(values, await fallback.QueryAsync(name, QueryType.TXT, cancellationToken: cancellationToken));
        }
        catch (DnsResponseException)
        {
            // 传播未完成。
        }

        return values;
    }

    private static void AddTxt(HashSet<string> values, IDnsQueryResponse response)
    {
        foreach (var record in response.Answers.TxtRecords())
        {
            foreach (var text in record.Text)
            {
                values.Add(text);
            }
        }
    }
}
