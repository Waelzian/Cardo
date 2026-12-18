using Cardo.Certificates.Models;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Certes;
using Certes.Acme;
using Certes.Acme.Resource;
using Microsoft.Extensions.Logging;

namespace Cardo.Certificates.Services;

public sealed partial class AcmeOrderRunner
{
    private async Task RunHttp01AuthorizationsAsync(
        CertificateOrder order,
        IOrderContext orderContext,
        CertificateIssuer issuer,
        CancellationToken cancellationToken)
    {
        if (httpResponder is null)
        {
            throw BusinessErrorException.Conflict(
                "http01_responder_missing",
                "控制面未装配 APISIX HTTP-01 应答器。");
        }

        var credentials = issuers.ReadCredentials(issuer);
        var deploymentId = CertificateIssuerTestService.TryParseDeploymentId(credentials);
        var records = CertificateOrderJson.ParseDnsRecords(order.DnsRecords).ToList();
        var pending = new List<(IChallengeContext Challenge, string Domain, string Token)>();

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
            if (identifier.StartsWith("*.", StringComparison.Ordinal))
            {
                throw BusinessErrorException.Invalid(
                    "http01_wildcard_unsupported",
                    "HTTP-01 不支持通配符域名，请改用 DNS-01 签发配置。");
            }

            var challenge = await authz.Http()
                ?? throw BusinessErrorException.Conflict(
                    "http01_challenge_unavailable",
                    $"ACME 授权未提供 {identifier} 的 HTTP-01 挑战。");

            await httpResponder.PresentAsync(
                deploymentId,
                identifier,
                challenge.Token,
                challenge.KeyAuthz,
                cancellationToken);

            if (!records.Any(x =>
                    x.Provider == CertificateIssuerProviders.Http01
                    && x.Domain == identifier
                    && x.RecordId == challenge.Token))
            {
                records.Add(new StoredDnsRecord(
                    CertificateIssuerProviders.Http01,
                    identifier,
                    string.Empty,
                    string.Empty,
                    challenge.Token,
                    string.Empty,
                    challenge.KeyAuthz));
            }

            await PersistAsync(order, records, CertificateOrderStages.DnsCreated, cancellationToken);
            pending.Add((challenge, identifier, challenge.Token));
        }

        if (pending.Count == 0)
        {
            order.Stage = CertificateOrderStages.ChallengeValid;
            await PersistAsync(order, records, order.Stage, cancellationToken);
            return;
        }

        await PersistAsync(order, records, CertificateOrderStages.DnsReady, cancellationToken);

        try
        {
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
                        resource.Error?.ToString() ?? "ACME HTTP-01 挑战校验失败。");
                }

                await item.Challenge.Validate();
                await WaitForAuthorizationAsync(item.Challenge, cancellationToken);
            }

            await PersistAsync(order, records, CertificateOrderStages.ChallengeValid, cancellationToken);
        }
        finally
        {
            foreach (var item in pending)
            {
                await TryCleanupHttp01Async(deploymentId, item.Domain, item.Token, records, cancellationToken);
            }

            order.DnsRecords = CertificateOrderJson.SerializeDnsRecords(records);
            order.UpdatedAt = clock.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
        }
    }

    private async Task<bool> TryCleanupHttp01Async(
        Guid? deploymentId,
        string domain,
        string token,
        List<StoredDnsRecord>? records,
        CancellationToken cancellationToken)
    {
        if (httpResponder is null)
        {
            return false;
        }

        try
        {
            await httpResponder.CleanupAsync(
                deploymentId,
                domain,
                token,
                cancellationToken.IsCancellationRequested ? CancellationToken.None : cancellationToken);
            records?.RemoveAll(x =>
                x.Provider == CertificateIssuerProviders.Http01
                && x.Domain == domain
                && x.RecordId == token);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "清理 APISIX HTTP-01 临时路由失败：domain={Domain}", domain);
            return false;
        }
    }
}
