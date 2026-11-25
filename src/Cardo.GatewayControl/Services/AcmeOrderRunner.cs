using System.Security.Cryptography;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Models;
using Cardo.GatewayControl.Security.Dns;
using Cardo.Shared.Abstractions;
using Certes;
using Certes.Acme;
using Certes.Acme.Resource;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// ACME 订单的 DNS 与协议步骤。每一步推进后都把阶段写回订单，
/// 控制面重启后可以从订单 URL 继续，而不是重新下单。
/// </summary>
public sealed class AcmeOrderRunner(
    CardoDbContext db,
    CertificateIssuerService issuers,
    DnsProviderResolver dnsProviders,
    DnsPropagation propagation,
    IClock clock,
    ILogger<AcmeOrderRunner> logger)
{
    public async Task RunAuthorizationsAsync(
        CertificateOrder order,
        IOrderContext orderContext,
        IAcmeContext acme,
        CertificateIssuer issuer,
        CancellationToken cancellationToken)
    {
        var credentials = issuers.ReadCredentials(issuer);
        var provider = dnsProviders.Resolve(issuer.Provider);
        var records = CertificateOrderJson.ParseDnsRecords(order.DnsRecords).ToList();
        var pending = new List<(IChallengeContext Challenge, DnsZone Zone, string Relative, string Value)>();

        foreach (var authz in await orderContext.Authorizations())
        {
            var resource = await authz.Resource();

            if (resource.Status == AuthorizationStatus.Valid)
            {
                continue;
            }

            if (resource.Status == AuthorizationStatus.Invalid)
            {
                throw BusinessErrorException.Conflict(
                    "acme_authorization_invalid",
                    "ACME 授权已失效。");
            }

            var identifier = resource.Identifier.Value;
            var challenge = await authz.Dns();
            var txtValue = acme.AccountKey.DnsTxt(challenge.Token);
            var existing = records.FirstOrDefault(
                x => x.Domain == identifier && x.Value == txtValue);

            DnsZone zone;

            if (existing is not null)
            {
                zone = new DnsZone(existing.ZoneName, existing.ZoneId);
                var relative = ChallengeName(identifier, zone);
                var listed = await provider.ListTxtAsync(credentials, zone, relative, cancellationToken);

                if (!listed.Any(x => x.Value == txtValue))
                {
                    await TryDeleteAsync(provider, credentials, zone, existing.RecordId, cancellationToken);
                    records.Remove(existing);

                    var created = await provider.CreateTxtAsync(
                        credentials,
                        zone,
                        relative,
                        txtValue,
                        cancellationToken);

                    records.Add(new StoredDnsRecord(
                        issuer.Provider,
                        identifier,
                        zone.Name,
                        zone.Id,
                        created.Id,
                        relative,
                        txtValue));

                    await PersistAsync(order, records, CertificateOrderStages.DnsCreated, cancellationToken);
                }

                pending.Add((challenge, zone, relative, txtValue));
                continue;
            }

            zone = await provider.ResolveZoneAsync(credentials, identifier, cancellationToken);
            var relativeName = ChallengeName(identifier, zone);
            var record = await provider.CreateTxtAsync(
                credentials,
                zone,
                relativeName,
                txtValue,
                cancellationToken);

            records.Add(new StoredDnsRecord(
                issuer.Provider,
                identifier,
                zone.Name,
                zone.Id,
                record.Id,
                relativeName,
                txtValue));

            await PersistAsync(order, records, CertificateOrderStages.DnsCreated, cancellationToken);
            pending.Add((challenge, zone, relativeName, txtValue));
        }

        if (pending.Count == 0)
        {
            order.Stage = CertificateOrderStages.ChallengeValid;
            await PersistAsync(order, records, order.Stage, cancellationToken);
            return;
        }

        var skipPropagation = credentials["skipPropagation"]?.GetValue<bool>() == true;

        foreach (var group in pending.GroupBy(x => (x.Zone.Name, x.Relative)))
        {
            if (skipPropagation)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
                continue;
            }

            var timeout = TimeSpan.FromSeconds(
                issuer.Provider == CertificateIssuerProviders.Aliyun ? 600 : 120);

            await propagation.WaitForTxtAsync(
                provider,
                issuer,
                credentials,
                group.First().Zone,
                group.Key.Relative,
                group.Select(x => x.Value).ToList(),
                timeout,
                cancellationToken);
        }

        await PersistAsync(order, records, CertificateOrderStages.DnsReady, cancellationToken);

        foreach (var item in pending)
        {
            var resource = await item.Challenge.Resource();

            if (resource.Status == ChallengeStatus.Valid)
            {
                continue;
            }

            if (resource.Status == ChallengeStatus.Invalid)
            {
                throw BusinessErrorException.Conflict(
                    "acme_challenge_invalid",
                    resource.Error?.ToString() ?? "ACME 挑战校验失败。");
            }

            await item.Challenge.Validate();
            await WaitForAuthorizationAsync(item.Challenge, cancellationToken);
        }

        await PersistAsync(order, records, CertificateOrderStages.ChallengeValid, cancellationToken);
    }

    public async Task FinalizeAsync(
        CertificateOrder order,
        IOrderContext orderContext,
        IKey certKey,
        CancellationToken cancellationToken)
    {
        var resource = await orderContext.Resource();

        if (resource.Status == OrderStatus.Invalid)
        {
            throw BusinessErrorException.Conflict(
                "acme_order_invalid",
                resource.Error?.ToString() ?? "ACME 订单失败。");
        }

        if (resource.Status == OrderStatus.Pending)
        {
            var deadline = clock.UtcNow.AddMinutes(1);

            while (resource.Status == OrderStatus.Pending && clock.UtcNow < deadline)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
                resource = await orderContext.Resource();
            }

            if (resource.Status == OrderStatus.Pending)
            {
                throw BusinessErrorException.Conflict(
                    "acme_order_not_ready",
                    "ACME 订单尚未就绪。");
            }
        }

        if (resource.Status == OrderStatus.Valid)
        {
            order.Status = CertificateOrderStatuses.Valid;
            order.Stage = CertificateOrderStages.Downloading;
            await PersistAsync(order, null, order.Stage, cancellationToken);
            return;
        }

        if (resource.Status == OrderStatus.Ready)
        {
            var csr = await orderContext.CreateCsr(certKey);

            try
            {
                await orderContext.Finalize(csr.Generate());
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var current = await orderContext.Resource();

                if (current.Status is not (OrderStatus.Processing or OrderStatus.Valid))
                {
                    throw;
                }
            }

            order.Status = CertificateOrderStatuses.Processing;
            order.Stage = CertificateOrderStages.Finalized;
            await PersistAsync(order, null, order.Stage, cancellationToken);
        }

        await WaitForOrderAsync(orderContext, cancellationToken);

        order.Status = CertificateOrderStatuses.Valid;
        order.Stage = CertificateOrderStages.Downloading;
        await PersistAsync(order, null, order.Stage, cancellationToken);
    }

    public async Task<string> DownloadAsync(
        CertificateOrder order,
        IOrderContext orderContext,
        IKey certKey,
        CancellationToken cancellationToken)
    {
        var chain = await orderContext.Download();
        var fullPem = chain.ToPem(certKey);

        order.Status = CertificateOrderStatuses.Valid;
        order.Stage = CertificateOrderStages.Downloading;
        await PersistAsync(order, null, order.Stage, cancellationToken);

        return fullPem;
    }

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

        try
        {
            var credentials = issuers.ReadCredentials(issuer);
            var provider = dnsProviders.Resolve(issuer.Provider);

            foreach (var record in records)
            {
                await TryDeleteAsync(
                    provider,
                    credentials,
                    new DnsZone(record.ZoneName, record.ZoneId),
                    record.RecordId,
                    cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "清理 ACME 订单 {OrderId} 的 DNS 记录失败。", order.Id);
        }

        order.DnsRecords = "[]";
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

    private async Task TryDeleteAsync(
        IDnsProvider provider,
        System.Text.Json.Nodes.JsonObject credentials,
        DnsZone zone,
        string recordId,
        CancellationToken cancellationToken)
    {
        try
        {
            await provider.DeleteAsync(credentials, zone, recordId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "删除 ACME TXT 记录 {RecordId} 失败。", recordId);
        }
    }

    private async Task WaitForAuthorizationAsync(
        IChallengeContext challenge,
        CancellationToken cancellationToken)
    {
        var deadline = clock.UtcNow.AddMinutes(2);

        while (clock.UtcNow < deadline)
        {
            var resource = await challenge.Resource();

            if (resource.Status == ChallengeStatus.Valid)
            {
                return;
            }

            if (resource.Status == ChallengeStatus.Invalid)
            {
                throw BusinessErrorException.Conflict(
                    "acme_challenge_invalid",
                    resource.Error?.ToString() ?? "ACME 挑战校验失败。");
            }

            await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
        }

        throw BusinessErrorException.Conflict("acme_challenge_timeout", "ACME 挑战校验超时。");
    }

    private async Task WaitForOrderAsync(
        IOrderContext order,
        CancellationToken cancellationToken)
    {
        var deadline = clock.UtcNow.AddMinutes(3);

        while (clock.UtcNow < deadline)
        {
            var resource = await order.Resource();

            if (resource.Status == OrderStatus.Valid)
            {
                return;
            }

            if (resource.Status == OrderStatus.Invalid)
            {
                throw BusinessErrorException.Conflict(
                    "acme_order_invalid",
                    resource.Error?.ToString() ?? "ACME 订单失败。");
            }

            await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
        }

        throw BusinessErrorException.Conflict("acme_order_timeout", "ACME 订单处理超时。");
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
