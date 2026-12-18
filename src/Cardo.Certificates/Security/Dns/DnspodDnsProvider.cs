using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using TencentCloud.Common;
using TencentCloud.Common.Profile;
using TencentCloud.Dnspod.V20210323;
using TencentCloud.Dnspod.V20210323.Models;

namespace Cardo.Certificates.Security.Dns;

/// <summary>腾讯云 DNSPod TXT 记录管理。</summary>
public sealed class DnspodDnsProvider : IDnsProvider
{
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(30);

    public string Name => CertificateIssuerProviders.Dnspod;

    public async Task TestAsync(JsonObject credentials, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var client = CreateClient(credentials);
        await client.DescribeDomainList(new DescribeDomainListRequest { Limit = 1 })
            .WaitAsync(OperationTimeout, cancellationToken);
    }

    public async Task<DnsZone> ResolveZoneAsync(
        JsonObject credentials,
        string domain,
        CancellationToken cancellationToken)
    {
        var client = CreateClient(credentials);
        foreach (var suffix in IDnsProvider.DomainSuffixes(domain))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var response = await client.DescribeDomain(new DescribeDomainRequest { Domain = suffix })
                    .WaitAsync(OperationTimeout, cancellationToken);
                if (response.DomainInfo is not null)
                {
                    return new DnsZone(suffix, response.DomainInfo.DomainId?.ToString() ?? suffix);
                }
            }
            catch (TencentCloudSDKException ex) when (IsNotFound(ex))
            {
                // 继续尝试更短的父域名。
            }
        }

        throw BusinessErrorException.Invalid(
            "dns_zone_not_found",
            $"腾讯云 DNSPod 中找不到 {domain} 所属域名。");
    }

    public async Task<IReadOnlyList<DnsTxtRecord>> ListTxtAsync(
        JsonObject credentials,
        DnsZone zone,
        string relativeName,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var client = CreateClient(credentials);
        var subDomain = string.IsNullOrEmpty(relativeName) ? "@" : relativeName;

        try
        {
            var response = await client.DescribeRecordList(new DescribeRecordListRequest
            {
                Domain = zone.Name,
                SubDomain = subDomain,
                RecordType = "TXT",
                Limit = 100,
            }).WaitAsync(OperationTimeout, cancellationToken);

            return (response.RecordList ?? [])
                .Where(x => x.RecordId is not null && x.Value is not null)
                .Select(x => new DnsTxtRecord(
                    x.RecordId!.Value.ToString(),
                    x.Name ?? subDomain,
                    x.Value!))
                .ToList();
        }
        catch (TencentCloudSDKException ex) when (IsNotFound(ex))
        {
            return [];
        }
    }

    public async Task<DnsTxtRecord> CreateTxtAsync(
        JsonObject credentials,
        DnsZone zone,
        string relativeName,
        string value,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var client = CreateClient(credentials);
        var subDomain = string.IsNullOrEmpty(relativeName) ? "@" : relativeName;

        var response = await client.CreateRecord(new CreateRecordRequest
        {
            Domain = zone.Name,
            SubDomain = subDomain,
            RecordType = "TXT",
            RecordLine = "默认",
            Value = value,
            TTL = 600,
        }).WaitAsync(OperationTimeout, cancellationToken);

        var id = response.RecordId?.ToString()
            ?? throw new InvalidOperationException("DNSPod 未返回 RecordId。");
        return new DnsTxtRecord(id, subDomain, value);
    }

    public async Task DeleteAsync(
        JsonObject credentials,
        DnsZone zone,
        string recordId,
        CancellationToken cancellationToken)
    {
        if (!ulong.TryParse(recordId, out var numericId))
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var client = CreateClient(credentials);
        try
        {
            await client.DeleteRecord(new DeleteRecordRequest
            {
                Domain = zone.Name,
                RecordId = numericId,
            }).WaitAsync(OperationTimeout, cancellationToken);
        }
        catch (TencentCloudSDKException ex) when (IsNotFound(ex))
        {
            // 已清理则视为幂等成功。
        }
    }

    private static DnspodClient CreateClient(JsonObject credentials)
    {
        var secretId = credentials["secretId"]?.GetValue<string>()?.Trim()
            ?? throw BusinessErrorException.Invalid("invalid_credentials", "缺少 DNSPod secretId。");
        var secretKey = credentials["secretKey"]?.GetValue<string>()?.Trim()
            ?? throw BusinessErrorException.Invalid("invalid_credentials", "缺少 DNSPod secretKey。");
        var endpoint = credentials["endpoint"]?.GetValue<string>()?.Trim();

        var profile = new ClientProfile();
        if (!string.IsNullOrWhiteSpace(endpoint))
        {
            if (Uri.TryCreate(endpoint, UriKind.Absolute, out var uri))
            {
                endpoint = uri.Authority;
            }

            profile.HttpProfile = new HttpProfile { Endpoint = endpoint };
        }

        return new DnspodClient(
            new TencentCloud.Common.Credential { SecretId = secretId, SecretKey = secretKey },
            string.Empty,
            profile);
    }

    private static bool IsNotFound(TencentCloudSDKException ex)
        => ex.ErrorCode.StartsWith("ResourceNotFound", StringComparison.OrdinalIgnoreCase);
}
