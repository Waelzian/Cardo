using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Models;
using Cardo.GatewayControl.Security;
using Cardo.GatewayControl.Security.Dns;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Certes;
using Certes.Acme;
using Certes.Acme.Resource;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// ACME DNS-01 签发与续期：账户密钥、DNS 凭据与证书私钥都加密保存；
/// 成功后写证书对象并生成 source=acme 的仅证书系统发布。
/// </summary>
public sealed class AcmeCertificateService(
    CardoDbContext db,
    CertificateIssuerService issuers,
    DnsProviderResolver dnsProviders,
    DnsPropagation propagation,
    GatewaySecretProtector protector,
    CertificateSyncReleaseService systemReleases,
    AuditEventWriter audit,
    IClock clock,
    ILogger<AcmeCertificateService> logger)
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public async Task IssueAsync(
        Guid certificateId,
        bool renewal,
        CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken);

        try
        {
            await IssueCoreAsync(certificateId, renewal, cancellationToken);
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task IssueCoreAsync(
        Guid certificateId,
        bool renewal,
        CancellationToken cancellationToken)
    {
        var certificate = await db.GatewayCertificates
            .Include(x => x.AcmeIssuer)
            .FirstOrDefaultAsync(x => x.Id == certificateId, cancellationToken);

        if (certificate is null
            || certificate.Source != CertificateSources.Acme
            || certificate.AcmeIssuer is null)
        {
            return;
        }

        var issuer = certificate.AcmeIssuer;

        if (!issuer.Enabled)
        {
            await FailAsync(certificate, "签发配置已停用。", cancellationToken);
            return;
        }

        certificate.Status = CertificateStatuses.Issuing;
        certificate.LastAttemptAt = clock.UtcNow;
        certificate.LastError = null;
        await db.SaveChangesAsync(cancellationToken);

        var createdRecords = new List<(IDnsProvider Provider, JsonObject Credentials, DnsZone Zone, string Id)>();

        try
        {
            var credentials = issuers.ReadCredentials(issuer);
            var provider = dnsProviders.Resolve(issuer.Provider);
            var accountKey = LoadOrCreateAccountKey(issuer);

            if (db.Entry(issuer).State == EntityState.Modified)
            {
                // 账户密钥单独写入，避免与证书更新共享并发令牌。
                db.Entry(issuer).State = EntityState.Detached;
                await db.CertificateIssuers
                    .Where(x => x.Id == issuer.Id)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(x => x.AccountKeyCiphertext, issuer.AccountKeyCiphertext)
                            .SetProperty(x => x.UpdatedAt, issuer.UpdatedAt),
                        cancellationToken);
            }

            var directoryUri = DirectoryUri(issuer.AcmeDirectory);
            var acmeHttp = new HttpClientHandler();

            // Pebble 使用自签证书；只对回环目录放宽证书校验，生产 CA 保持严格校验。
            if (directoryUri.IsLoopback)
            {
                acmeHttp.ServerCertificateCustomValidationCallback = (_, _, _, _) => true;
            }

            var acme = new AcmeContext(
                directoryUri,
                accountKey,
                new AcmeHttpClient(directoryUri, new HttpClient(acmeHttp)));
            await acme.NewAccount(issuer.AccountEmail, true);

            var domains = certificate.AcmeDomains.Count > 0
                ? certificate.AcmeDomains
                : certificate.Snis;
            var authorizations = await acme.NewOrder(domains);
            var pending = new List<(IChallengeContext Challenge, DnsZone Zone, string Relative, string Value)>();

            foreach (var authz in await authorizations.Authorizations())
            {
                var resource = await authz.Resource();

                if (resource.Status == AuthorizationStatus.Valid)
                {
                    // Pebble/CA 可能复用已完成的授权，不再重复下单挑战。
                    continue;
                }

                var identifier = resource.Identifier.Value;
                var challenge = await authz.Dns();
                var txtValue = acme.AccountKey.DnsTxt(challenge.Token);
                var zone = await provider.ResolveZoneAsync(credentials, identifier, cancellationToken);
                var relative = IDnsProvider.RelativeName(identifier, zone);
                var challengeName = relative.Length == 0
                    ? "_acme-challenge"
                    : $"_acme-challenge.{relative}";

                var record = await provider.CreateTxtAsync(
                    credentials,
                    zone,
                    challengeName,
                    txtValue,
                    cancellationToken);
                createdRecords.Add((provider, credentials, zone, record.Id));
                pending.Add((challenge, zone, challengeName, txtValue));
            }

            var skipPropagation = credentials["skipPropagation"]?.GetValue<bool>() == true;

            foreach (var group in pending.GroupBy(x => (x.Zone.Name, x.Relative)))
            {
                if (skipPropagation)
                {
                    // 本机 Pebble + challtestsrv 的 TXT 同步是即时的；生产凭据不得开启此开关。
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

            foreach (var item in pending)
            {
                await item.Challenge.Validate();
                await WaitForAuthorizationAsync(acme, item.Challenge, cancellationToken);
            }

            var certKey = KeyFactory.NewKey(KeyAlgorithm.RS256);
            var csr = await authorizations.CreateCsr(certKey);
            await authorizations.Finalize(csr.Generate());
            await WaitForOrderAsync(authorizations, cancellationToken);
            var chain = await authorizations.Download();
            var fullPem = chain.ToPem(certKey);
            var certPem = PemUtil.CertificateOnly(fullPem);
            var keyPem = certKey.ToPem();

            using var leaf = X509Certificate2.CreateFromPem(certPem);
            certificate.Pairs = CertificateMaterialJson.Serialize(
            [
                new CertificateMaterial(
                    certPem,
                    protector.ProtectCertificateKey(keyPem),
                    GatewaySecretProtector.Fingerprint(keyPem)),
            ]);
            certificate.Snis = domains.ToList();
            certificate.Status = CertificateStatuses.Issued;
            certificate.NotBefore = leaf.NotBefore.ToUniversalTime();
            certificate.ExpiresAt = leaf.NotAfter.ToUniversalTime();
            certificate.LastIssuedAt = clock.UtcNow;
            certificate.RenewalFailures = 0;
            certificate.UpdatedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);

            try
            {
                await systemReleases.CreateAsync(certificate, keyPem, cancellationToken);
            }
            catch (Exception ex) when (ex is BusinessErrorException or InvalidOperationException)
            {
                certificate.Status = CertificateStatuses.SyncFailed;
                certificate.LastError = Truncate($"证书已签发，但系统发布未创建：{ex.Message}");
                certificate.UpdatedAt = clock.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
                await WriteAuditAsync("gateway.certificate.sync_failed", certificate, ex.Message, cancellationToken);
                return;
            }

            await WriteAuditAsync(
                renewal ? "gateway.certificate.renewed" : "gateway.certificate.issued",
                certificate,
                null,
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(
                ex,
                "ACME 证书 {CertificateId} 签发失败。",
                certificateId);

            certificate.Status = certificate.Pairs == "[]"
                ? CertificateStatuses.Failed
                : CertificateStatuses.Issued;
            certificate.RenewalFailures++;
            certificate.LastError = Truncate(ex.Message);
            certificate.UpdatedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            await WriteAuditAsync("gateway.certificate.issue_failed", certificate, ex.Message, cancellationToken);
        }
        finally
        {
            foreach (var record in createdRecords)
            {
                try
                {
                    await record.Provider.DeleteAsync(
                        record.Credentials,
                        record.Zone,
                        record.Id,
                        CancellationToken.None);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "清理 ACME TXT 记录 {RecordId} 失败。", record.Id);
                }
            }
        }
    }

    /// <summary>读取 ARI 建议续期窗口；CA 不支持或读取失败时返回 null，由提前天数回退。</summary>
    public async Task<DateTimeOffset?> GetAriRenewalStartAsync(
        Guid certificateId,
        CancellationToken cancellationToken)
    {
        var certificate = await db.GatewayCertificates
            .Include(x => x.AcmeIssuer)
            .FirstOrDefaultAsync(x => x.Id == certificateId, cancellationToken);

        if (certificate?.AcmeIssuer is not { } issuer
            || string.IsNullOrWhiteSpace(issuer.AccountKeyCiphertext))
        {
            return null;
        }

        var material = CertificateMaterialJson.Parse(certificate.Pairs).FirstOrDefault();

        if (material is null)
        {
            return null;
        }

        try
        {
            var accountKey = KeyFactory.FromPem(
                protector.UnprotectIssuerSecret(issuer.AccountKeyCiphertext));
            var directoryUri = DirectoryUri(issuer.AcmeDirectory);
            var handler = new HttpClientHandler();

            if (directoryUri.IsLoopback)
            {
                handler.ServerCertificateCustomValidationCallback = (_, _, _, _) => true;
            }

            var acme = new AcmeContext(
                directoryUri,
                accountKey,
                new AcmeHttpClient(directoryUri, new HttpClient(handler)));
            var chain = new CertificateChain(material.Cert);
            var certificateAriId = chain.GetRenewalInfoCertificateId();
            var info = await acme.GetRenewalInfo(certificateAriId);

            return info.SuggestedWindow.Start;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "证书 {CertificateId} 的 ARI 不可用，回退到提前天数。", certificateId);
            return null;
        }
    }

    private static Uri DirectoryUri(string directory)
    {
        if (directory.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            && Uri.TryCreate(directory, UriKind.Absolute, out var custom))
        {
            return custom;
        }

        return directory == AcmeDirectories.LetsEncryptProduction
            ? WellKnownServers.LetsEncryptV2
            : WellKnownServers.LetsEncryptStagingV2;
    }

    private IKey LoadOrCreateAccountKey(CertificateIssuer issuer)
    {
        if (!string.IsNullOrWhiteSpace(issuer.AccountKeyCiphertext))
        {
            return KeyFactory.FromPem(protector.UnprotectIssuerSecret(issuer.AccountKeyCiphertext));
        }

        var key = KeyFactory.NewKey(KeyAlgorithm.ES256);
        issuer.AccountKeyCiphertext = protector.ProtectIssuerSecret(key.ToPem());
        issuer.UpdatedAt = clock.UtcNow;
        return key;
    }

    private static async Task WaitForAuthorizationAsync(
        IAcmeContext acme,
        IChallengeContext challenge,
        CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow.AddMinutes(2);

        while (DateTimeOffset.UtcNow < deadline)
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

    private static async Task WaitForOrderAsync(
        IOrderContext order,
        CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow.AddMinutes(3);

        while (DateTimeOffset.UtcNow < deadline)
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

    private async Task FailAsync(
        GatewayCertificate certificate,
        string error,
        CancellationToken cancellationToken)
    {
        certificate.Status = CertificateStatuses.Failed;
        certificate.LastError = Truncate(error);
        certificate.LastAttemptAt = clock.UtcNow;
        certificate.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.certificate.issue_failed", certificate, error, cancellationToken);
    }

    private Task WriteAuditAsync(
        string action,
        GatewayCertificate certificate,
        string? error,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            null,
            "acme",
            "gateway_certificate",
            certificate.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                deployment_id = certificate.DeploymentId,
                domains = certificate.AcmeDomains,
                error,
            }),
            null,
            cancellationToken);

    private static string Truncate(string value)
        => value.Length <= 1000 ? value : value[..1000];
}
