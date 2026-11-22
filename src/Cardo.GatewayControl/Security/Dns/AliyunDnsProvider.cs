using System.Text.Json.Nodes;
using AlibabaCloud.OpenApiClient.Models;
using AlibabaCloud.SDK.Alidns20150109.Models;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using AlidnsClient = AlibabaCloud.SDK.Alidns20150109.Client;

namespace Cardo.GatewayControl.Security.Dns;

/// <summary>阿里云 Alidns：专用 RAM 用户；record id 用于精确清理共享 TXT 名的兄弟记录。</summary>
public sealed class AliyunDnsProvider : IDnsProvider
{
    public string Name => CertificateIssuerProviders.Aliyun;

    public async Task TestAsync(JsonObject credentials, CancellationToken cancellationToken)
    {
        var client = CreateClient(credentials);
        await client.DescribeDomainsAsync(new DescribeDomainsRequest { PageSize = 1 });
    }

    public async Task<DnsZone> ResolveZoneAsync(
        JsonObject credentials,
        string domain,
        CancellationToken cancellationToken)
    {
        var client = CreateClient(credentials);
        var response = await client.DescribeDomainsAsync(new DescribeDomainsRequest
        {
            PageSize = 100,
            PageNumber = 1,
        });

        var domains = response.Body?.Domains?.Domain ?? [];
        var suffixes = IDnsProvider.DomainSuffixes(domain)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var match = domains
            .Where(x => x.DomainName is not null && suffixes.Contains(x.DomainName))
            .OrderByDescending(x => x.DomainName!.Length)
            .FirstOrDefault();

        if (match?.DomainName is not { } name)
        {
            throw BusinessErrorException.Invalid(
                "dns_zone_not_found",
                $"阿里云 DNS 中找不到 {domain} 所属域名。");
        }

        return new DnsZone(name, name);
    }

    public async Task<IReadOnlyList<DnsTxtRecord>> ListTxtAsync(
        JsonObject credentials,
        DnsZone zone,
        string relativeName,
        CancellationToken cancellationToken)
    {
        var client = CreateClient(credentials);
        var response = await client.DescribeDomainRecordsAsync(new DescribeDomainRecordsRequest
        {
            DomainName = zone.Name,
            RRKeyWord = relativeName,
            Type = "TXT",
            PageSize = 100,
            PageNumber = 1,
            SearchMode = "EXACT",
        });

        return (response.Body?.DomainRecords?.Record ?? [])
            .Where(x => string.Equals(x.RR, relativeName, StringComparison.OrdinalIgnoreCase))
            .Select(x => new DnsTxtRecord(
                x.RecordId ?? string.Empty,
                x.RR ?? relativeName,
                x.Value ?? string.Empty))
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
        var client = CreateClient(credentials);
        var response = await client.AddDomainRecordAsync(new AddDomainRecordRequest
        {
            DomainName = zone.Name,
            RR = relativeName,
            Type = "TXT",
            Value = value,
            TTL = 60,
        });

        var recordId = response.Body?.RecordId
                       ?? throw BusinessErrorException.Conflict(
                           "dns_record_failed",
                           "阿里云 DNS 未返回记录 ID。");

        return new DnsTxtRecord(recordId, relativeName, value);
    }

    public async Task DeleteAsync(
        JsonObject credentials,
        DnsZone zone,
        string recordId,
        CancellationToken cancellationToken)
    {
        var client = CreateClient(credentials);
        await client.DeleteDomainRecordAsync(new DeleteDomainRecordRequest
        {
            RecordId = recordId,
        });
    }

    private static AlidnsClient CreateClient(JsonObject credentials)
    {
        var accessKeyId = credentials["accessKeyId"]?.GetValue<string>();
        var accessKeySecret = credentials["accessKeySecret"]?.GetValue<string>();

        if (string.IsNullOrWhiteSpace(accessKeyId) || string.IsNullOrWhiteSpace(accessKeySecret))
        {
            throw BusinessErrorException.Invalid(
                "dns_credentials_missing",
                "阿里云凭据缺少 accessKeyId 或 accessKeySecret。");
        }

        var endpoint = credentials["endpoint"]?.GetValue<string>()?.Trim();
        var protocol = "https";
        var host = "alidns.aliyuncs.com";

        if (!string.IsNullOrWhiteSpace(endpoint))
        {
            if (Uri.TryCreate(endpoint, UriKind.Absolute, out var uri))
            {
                protocol = uri.Scheme;
                host = uri.Authority;
            }
            else
            {
                host = endpoint;
            }
        }

        return new AlidnsClient(new Config
        {
            AccessKeyId = accessKeyId,
            AccessKeySecret = accessKeySecret,
            Endpoint = host,
            Protocol = protocol,
        });
    }
}
