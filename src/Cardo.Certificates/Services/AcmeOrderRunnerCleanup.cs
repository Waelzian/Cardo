using Cardo.Certificates.Models;
using Cardo.Certificates.Security.Dns;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Certes;
using Certes.Acme;
using Certes.Acme.Resource;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.Certificates.Services;

public sealed partial class AcmeOrderRunner
{
    public async Task CleanupAsync(
        CertificateOrder order,
        CertificateIssuer issuer,
        CancellationToken cancellationToken)
    {
        var records = CertificateOrderJson.ParseDnsRecords(order.DnsRecords);

        if (records.Count == 0)
        {
            return;
        }

        var remaining = new List<StoredDnsRecord>();

        foreach (var group in records.GroupBy(x => x.Provider, StringComparer.Ordinal))
        {
            // 记录由哪个 provider 创建就用哪个 provider 清理；切过 issuer provider 的旧记录
            // 没有对应凭据时保留下来，交给人工或下次恢复处理，避免误用其他凭据。
            if (!string.Equals(group.Key, issuer.Provider, StringComparison.Ordinal)
                || string.IsNullOrWhiteSpace(group.Key))
            {
                logger.LogWarning(
                    "ACME 订单 {OrderId} 的 {Count} 条 DNS 记录来自 provider {Provider}，当前 issuer 为 {Current}，已保留。",
                    order.Id,
                    group.Count(),
                    group.Key,
                    issuer.Provider);
                remaining.AddRange(group);
                continue;
            }

            var credentials = issuers.ReadCredentials(issuer);
            if (group.Key == CertificateIssuerProviders.Http01)
            {
                var deploymentId = CertificateIssuerTestService.TryParseDeploymentId(credentials);
                foreach (var record in group)
                {
                    var cleaned = await TryCleanupHttp01Async(
                        deploymentId,
                        record.Domain,
                        record.RecordId,
                        null,
                        cancellationToken);
                    if (!cleaned)
                    {
                        remaining.Add(record);
                    }
                }

                continue;
            }

            var provider = dnsProviders.Resolve(group.Key);

            foreach (var record in group)
            {
                var deleted = await TryDeleteAsync(
                    provider,
                    credentials,
                    new DnsZone(record.ZoneName, record.ZoneId),
                    record.RecordId,
                    cancellationToken);

                if (!deleted)
                {
                    remaining.Add(record);
                }
            }
        }

        order.DnsRecords = CertificateOrderJson.SerializeDnsRecords(remaining);
        order.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task PersistAsync(
        CertificateOrder order,
        IReadOnlyList<StoredDnsRecord>? records,
        string stage,
        CancellationToken cancellationToken)
    {
        if (records is not null)
        {
            order.DnsRecords = CertificateOrderJson.SerializeDnsRecords(records);
        }

        order.Stage = stage;
        order.LastPolledAt = clock.UtcNow;
        order.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<bool> TryDeleteAsync(
        IDnsProvider provider,
        System.Text.Json.Nodes.JsonObject credentials,
        DnsZone zone,
        string recordId,
        CancellationToken cancellationToken)
    {
        try
        {
            await provider.DeleteAsync(credentials, zone, recordId, cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "删除 ACME TXT 记录 {RecordId} 失败，保留待重试。", recordId);
            return false;
        }
    }

    /// <summary>DNS-01 TXT 记录名固定为 _acme-challenge.&lt;domain&gt;；根域只保留前缀。</summary>
    private static string ChallengeName(string identifier, DnsZone zone)
    {
        var relative = IDnsProvider.RelativeName(identifier, zone);

        return relative.Length == 0
            ? "_acme-challenge"
            : $"_acme-challenge.{relative}";
    }
}
