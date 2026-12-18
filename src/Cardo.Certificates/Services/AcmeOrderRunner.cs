using Cardo.Certificates.Abstractions;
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

/// <summary>
/// ACME 订单的 DNS 与协议步骤。每一步推进后都把阶段写回订单，
/// 控制面重启后可以从订单 URL 继续，而不是重新下单。
/// </summary>
public sealed partial class AcmeOrderRunner
{
    private readonly CardoDbContext db;
    private readonly CertificateIssuerService issuers;
    private readonly DnsProviderResolver dnsProviders;
    private readonly DnsPropagation propagation;
    private readonly IClock clock;
    private readonly ILogger<AcmeOrderRunner> logger;
    private readonly IAcmeHttpChallengeResponder? httpResponder;

    public AcmeOrderRunner(
        CardoDbContext db,
        CertificateIssuerService issuers,
        DnsProviderResolver dnsProviders,
        DnsPropagation propagation,
        IClock clock,
        ILogger<AcmeOrderRunner> logger,
        IAcmeHttpChallengeResponder? httpResponder = null)
    {
        this.db = db;
        this.issuers = issuers;
        this.dnsProviders = dnsProviders;
        this.propagation = propagation;
        this.clock = clock;
        this.logger = logger;
        this.httpResponder = httpResponder;
    }

    public async Task RunAuthorizationsAsync(
        CertificateOrder order,
        IOrderContext orderContext,
        IAcmeContext acme,
        CertificateIssuer issuer,
        CancellationToken cancellationToken)
    {
        if (issuer.Provider == CertificateIssuerProviders.Http01)
        {
            await RunHttp01AuthorizationsAsync(order, orderContext, issuer, cancellationToken);
            return;
        }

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
                    var deleted = await TryDeleteAsync(
                        provider,
                        credentials,
                        zone,
                        existing.RecordId,
                        cancellationToken);

                    if (deleted)
                    {
                        records.Remove(existing);
                    }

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
}
