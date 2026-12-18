using System.Text.Json.Nodes;
using Amazon;
using Amazon.Route53;
using Amazon.Route53.Model;
using Amazon.Runtime;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;

namespace Cardo.Certificates.Security.Dns;

/// <summary>AWS Route 53 TXT 记录管理。</summary>
public sealed class Route53DnsProvider : IDnsProvider
{
    public string Name => CertificateIssuerProviders.Route53;

    public async Task TestAsync(JsonObject credentials, CancellationToken cancellationToken)
    {
        using var client = CreateClient(credentials);
        await client.ListHostedZonesAsync(new ListHostedZonesRequest { MaxItems = "1" }, cancellationToken);
    }

    public async Task<DnsZone> ResolveZoneAsync(
        JsonObject credentials,
        string domain,
        CancellationToken cancellationToken)
    {
        using var client = CreateClient(credentials);
        foreach (var suffix in IDnsProvider.DomainSuffixes(domain))
        {
            var response = await client.ListHostedZonesByNameAsync(
                new ListHostedZonesByNameRequest { DNSName = suffix, MaxItems = "10" },
                cancellationToken);

            var zone = (response.HostedZones ?? [])
                .FirstOrDefault(x =>
                    x.Config?.PrivateZone != true
                    && string.Equals(x.Name?.TrimEnd('.'), suffix, StringComparison.OrdinalIgnoreCase));

            if (zone is not null && !string.IsNullOrWhiteSpace(zone.Id))
            {
                return new DnsZone(suffix, NormalizeZoneId(zone.Id));
            }
        }

        throw BusinessErrorException.Invalid(
            "dns_zone_not_found",
            $"AWS Route 53 中找不到 {domain} 所属公网 Hosted Zone。");
    }

    public async Task<IReadOnlyList<DnsTxtRecord>> ListTxtAsync(
        JsonObject credentials,
        DnsZone zone,
        string relativeName,
        CancellationToken cancellationToken)
    {
        using var client = CreateClient(credentials);
        var fqdn = BuildFqdn(zone, relativeName);
        var recordSet = await FindTxtRecordSetAsync(client, zone.Id, fqdn, cancellationToken);
        if (recordSet is null)
        {
            return [];
        }

        return (recordSet.ResourceRecords ?? [])
            .Select(x => Unquote(x.Value))
            .Where(x => !string.IsNullOrEmpty(x))
            .Select(val => new DnsTxtRecord($"{fqdn}|{val}", relativeName, val))
            .ToList();
    }

    public async Task<DnsTxtRecord> CreateTxtAsync(
        JsonObject credentials,
        DnsZone zone,
        string relativeName,
        string value,
        CancellationToken cancellationToken)
    {
        using var client = CreateClient(credentials);
        var fqdn = BuildFqdn(zone, relativeName);
        var existing = await FindTxtRecordSetAsync(client, zone.Id, fqdn, cancellationToken);
        var values = (existing?.ResourceRecords ?? [])
            .Select(x => x.Value)
            .ToHashSet(StringComparer.Ordinal);
        values.Add(Quote(value));

        await client.ChangeResourceRecordSetsAsync(
            new ChangeResourceRecordSetsRequest
            {
                HostedZoneId = zone.Id,
                ChangeBatch = new ChangeBatch
                {
                    Changes =
                    [
                        new Change
                        {
                            Action = ChangeAction.UPSERT,
                            ResourceRecordSet = new ResourceRecordSet
                            {
                                Name = fqdn,
                                Type = RRType.TXT,
                                TTL = 60,
                                ResourceRecords = values.Select(v => new ResourceRecord { Value = v }).ToList(),
                            },
                        },
                    ],
                },
            },
            cancellationToken);

        return new DnsTxtRecord($"{fqdn}|{value}", relativeName, value);
    }

    public async Task DeleteAsync(
        JsonObject credentials,
        DnsZone zone,
        string recordId,
        CancellationToken cancellationToken)
    {
        var sep = recordId.IndexOf('|');
        if (sep <= 0 || sep >= recordId.Length - 1)
        {
            return;
        }

        var fqdn = recordId[..sep];
        var targetValue = recordId[(sep + 1)..];
        var quotedTarget = Quote(targetValue);

        using var client = CreateClient(credentials);
        var existing = await FindTxtRecordSetAsync(client, zone.Id, fqdn, cancellationToken);
        if (existing is null)
        {
            return;
        }

        var remaining = (existing.ResourceRecords ?? [])
            .Where(x => !string.Equals(x.Value, quotedTarget, StringComparison.Ordinal))
            .ToList();

        var change = remaining.Count == 0
            ? new Change { Action = ChangeAction.DELETE, ResourceRecordSet = existing }
            : new Change
            {
                Action = ChangeAction.UPSERT,
                ResourceRecordSet = new ResourceRecordSet
                {
                    Name = existing.Name,
                    Type = RRType.TXT,
                    TTL = existing.TTL,
                    ResourceRecords = remaining,
                },
            };

        await client.ChangeResourceRecordSetsAsync(
            new ChangeResourceRecordSetsRequest
            {
                HostedZoneId = zone.Id,
                ChangeBatch = new ChangeBatch { Changes = [change] },
            },
            cancellationToken);
    }

    private static AmazonRoute53Client CreateClient(JsonObject credentials)
    {
        var keyId = credentials["accessKeyId"]?.GetValue<string>()?.Trim()
            ?? throw BusinessErrorException.Invalid("invalid_credentials", "缺少 Route 53 accessKeyId。");
        var secret = credentials["secretAccessKey"]?.GetValue<string>()?.Trim()
            ?? throw BusinessErrorException.Invalid("invalid_credentials", "缺少 Route 53 secretAccessKey。");
        var regionName = credentials["region"]?.GetValue<string>()?.Trim();
        var endpoint = credentials["endpoint"]?.GetValue<string>()?.Trim();

        var config = new AmazonRoute53Config
        {
            RegionEndpoint = RegionEndpoint.GetBySystemName(
                string.IsNullOrWhiteSpace(regionName) ? "us-east-1" : regionName),
        };
        if (!string.IsNullOrWhiteSpace(endpoint))
        {
            config.ServiceURL = endpoint;
        }

        return new AmazonRoute53Client(new BasicAWSCredentials(keyId, secret), config);
    }

    private static async Task<ResourceRecordSet?> FindTxtRecordSetAsync(
        IAmazonRoute53 client,
        string zoneId,
        string fqdn,
        CancellationToken cancellationToken)
    {
        var response = await client.ListResourceRecordSetsAsync(
            new ListResourceRecordSetsRequest
            {
                HostedZoneId = zoneId,
                StartRecordName = fqdn,
                StartRecordType = RRType.TXT,
                MaxItems = "10",
            },
            cancellationToken);

        return (response.ResourceRecordSets ?? [])
            .FirstOrDefault(x =>
                x.Type == RRType.TXT
                && string.Equals(x.Name?.TrimEnd('.'), fqdn.TrimEnd('.'), StringComparison.OrdinalIgnoreCase));
    }

    private static string BuildFqdn(DnsZone zone, string relativeName)
    {
        var name = string.IsNullOrEmpty(relativeName) ? zone.Name : $"{relativeName}.{zone.Name}";
        return name.EndsWith('.') ? name : name + ".";
    }

    private static string NormalizeZoneId(string id)
        => id.StartsWith("/hostedzone/", StringComparison.OrdinalIgnoreCase)
            ? id["/hostedzone/".Length..]
            : id;

    private static string Quote(string value)
        => value.StartsWith('"') && value.EndsWith('"') ? value : $"\"{value}\"";

    private static string Unquote(string? value)
        => string.IsNullOrEmpty(value) ? string.Empty : value.Trim('"');
}
