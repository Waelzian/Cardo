using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Models;
using Cardo.GatewayControl.Security;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Certes;
using Certes.Acme;
using Certes.Acme.Resource;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// ACME DNS-01 签发与续期。订单、DNS 记录与待用证书私钥在关键步骤后落库，
/// 控制面重启后按订单 URL 继续；超过 24 小时无进展则清理并重新下单。
/// </summary>
public sealed class AcmeCertificateService(
    CardoDbContext db,
    NpgsqlDataSource dataSource,
    AcmeContextFactory contexts,
    AcmeOrderRunner runner,
    GatewaySecretProtector protector,
    CertificateSyncReleaseService systemReleases,
    Background.AcmeIssuanceQueue issuanceQueue,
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
            // 进程内信号量只挡住本实例；数据库 advisory lock 阻止多实例对同一证书重复下单。
            await using var lease = await IssuanceLease.TryAcquireAsync(dataSource, certificateId, cancellationToken);

            if (lease is null)
            {
                logger.LogInformation(
                    "证书 {CertificateId} 正在由其他实例签发，跳过本轮。",
                    certificateId);
                return;
            }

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
            .Include(x => x.Deployment)
            .FirstOrDefaultAsync(x => x.Id == certificateId, cancellationToken);

        if (certificate is null
            || certificate.Source != CertificateSources.Acme
            || certificate.AcmeIssuer is null)
        {
            return;
        }

        if (certificate.Deployment is { DeletedAt: null } activeDeployment
            && !activeDeployment.CertificatePushEnabled)
        {
            logger.LogInformation(
                "证书 {CertificateId} 所属网关注册未开启证书推送，跳过签发。",
                certificateId);
            return;
        }

        var issuer = certificate.AcmeIssuer;
        var order = await FindActiveOrderAsync(certificateId, cancellationToken);

        if (certificate.Deployment is null || certificate.Deployment.DeletedAt is not null)
        {
            if (order is not null)
            {
                await FailOrderAsync(
                    certificate,
                    order,
                    issuer,
                    "网关实例已下线。",
                    recreate: false,
                    cancellationToken);
            }

            return;
        }

        if (!issuer.Enabled)
        {
            if (order is not null)
            {
                await FailOrderAsync(
                    certificate,
                    order,
                    issuer,
                    "签发配置已停用。",
                    recreate: false,
                    cancellationToken);
            }
            else
            {
                await FailCertificateAsync(certificate, "签发配置已停用。", cancellationToken);
            }

            return;
        }

        if (order is not null)
        {
            if (order.UpdatedAt <= clock.UtcNow - AcmeDefaults.OrderMaxAge)
            {
                await FailOrderAsync(
                    certificate,
                    order,
                    issuer,
                    "ACME 订单超过 24 小时没有进展。",
                    recreate: true,
                    cancellationToken);
                return;
            }

            await ResumeAsync(certificate, issuer, order, cancellationToken);
            return;
        }

        certificate.Status = CertificateStatuses.Issuing;
        certificate.LastAttemptAt = clock.UtcNow;
        certificate.LastError = null;
        await db.SaveChangesAsync(cancellationToken);

        var isRenewal = renewal && certificate.Pairs != "[]";
        CertificateOrder? createdOrder = null;

        try
        {
            var session = contexts.Create(issuer);
            await PersistAccountKeyIfCreatedAsync(issuer, session, cancellationToken);
            await session.Context.NewAccount(issuer.AccountEmail, true);

            var domains = (certificate.AcmeDomains.Count > 0
                    ? certificate.AcmeDomains
                    : certificate.Snis)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (domains.Count == 0)
            {
                throw BusinessErrorException.Conflict(
                    "acme_domains_missing",
                    "ACME 证书没有可签发的域名。");
            }

            var orderContext = await session.Context.NewOrder(domains);
            var orderUrl = orderContext.Location?.ToString();

            if (string.IsNullOrWhiteSpace(orderUrl))
            {
                throw BusinessErrorException.Conflict(
                    "acme_order_url_missing",
                    "ACME 订单没有返回 URL，无法恢复。");
            }

            var now = clock.UtcNow;
            createdOrder = new CertificateOrder
            {
                Id = Guid.CreateVersion7(),
                CertificateId = certificate.Id,
                DeploymentId = certificate.DeploymentId,
                Renewal = isRenewal,
                OrderUrl = orderUrl,
                Status = CertificateOrderStatuses.Pending,
                Stage = CertificateOrderStages.OrderCreated,
                Domains = domains,
                DnsRecords = "[]",
                CreatedAt = now,
                UpdatedAt = now,
            };

            db.CertificateOrders.Add(createdOrder);
            await db.SaveChangesAsync(cancellationToken);

            await RunNewOrderAsync(
                certificate,
                issuer,
                createdOrder,
                session.Context,
                orderContext,
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "ACME 证书 {CertificateId} 签发失败。", certificateId);

            if (createdOrder is null)
            {
                await FailCertificateAsync(certificate, ex.Message, cancellationToken);
            }
            else if (IsTerminal(ex))
            {
                await FailOrderAsync(
                    certificate,
                    createdOrder,
                    issuer,
                    ex.Message,
                    recreate: ShouldRecreate(ex),
                    cancellationToken);
            }
            else
            {
                await RecordTransientFailureAsync(certificate, createdOrder, ex.Message, cancellationToken);
            }
        }
    }

    private async Task ResumeAsync(
        GatewayCertificate certificate,
        CertificateIssuer issuer,
        CertificateOrder order,
        CancellationToken cancellationToken)
    {
        try
        {
            var session = contexts.Load(issuer);
            await session.Context.NewAccount(issuer.AccountEmail, true);

            if (!Uri.TryCreate(order.OrderUrl, UriKind.Absolute, out var orderUri))
            {
                throw BusinessErrorException.Conflict(
                    "acme_order_url_missing",
                    "ACME 订单 URL 不合法，无法恢复。");
            }

            var orderContext = session.Context.Order(orderUri);
            var resource = await orderContext.Resource();

            switch (resource.Status)
            {
                case OrderStatus.Invalid:
                    throw BusinessErrorException.Conflict(
                        "acme_order_invalid",
                        resource.Error?.ToString() ?? "ACME 订单失败。");

                case OrderStatus.Valid:
                {
                    var key = LoadOrderKey(order);
                    var fullPem = await runner.DownloadAsync(order, orderContext, key, cancellationToken);
                    await CompleteAsync(certificate, issuer, order, key, fullPem, cancellationToken);
                    return;
                }

                case OrderStatus.Processing:
                {
                    var key = LoadOrderKey(order);
                    await runner.FinalizeAsync(order, orderContext, key, cancellationToken);
                    var fullPem = await runner.DownloadAsync(order, orderContext, key, cancellationToken);
                    await CompleteAsync(certificate, issuer, order, key, fullPem, cancellationToken);
                    return;
                }

                case OrderStatus.Ready:
                {
                    var key = EnsureOrderKey(order, createIfMissing: true);
                    order.Status = CertificateOrderStatuses.Ready;
                    order.Stage = CertificateOrderStages.ReadyToFinalize;
                    await db.SaveChangesAsync(cancellationToken);

                    await runner.FinalizeAsync(order, orderContext, key, cancellationToken);
                    var fullPem = await runner.DownloadAsync(order, orderContext, key, cancellationToken);
                    await CompleteAsync(certificate, issuer, order, key, fullPem, cancellationToken);
                    return;
                }

                default:
                    await runner.RunAuthorizationsAsync(
                        order,
                        orderContext,
                        session.Context,
                        issuer,
                        cancellationToken);

                    order.Status = CertificateOrderStatuses.Ready;
                    order.Stage = CertificateOrderStages.ReadyToFinalize;
                    var newKey = EnsureOrderKey(order, createIfMissing: true);
                    await db.SaveChangesAsync(cancellationToken);

                    await runner.FinalizeAsync(order, orderContext, newKey, cancellationToken);
                    var downloaded = await runner.DownloadAsync(order, orderContext, newKey, cancellationToken);
                    await CompleteAsync(certificate, issuer, order, newKey, downloaded, cancellationToken);
                    return;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "ACME 订单 {OrderId} 恢复失败。", order.Id);

            if (IsTerminal(ex))
            {
                await FailOrderAsync(
                    certificate,
                    order,
                    issuer,
                    ex.Message,
                    recreate: ShouldRecreate(ex),
                    cancellationToken);
            }
            else
            {
                await RecordTransientFailureAsync(certificate, order, ex.Message, cancellationToken);
            }
        }
    }

    private async Task RunNewOrderAsync(
        GatewayCertificate certificate,
        CertificateIssuer issuer,
        CertificateOrder order,
        IAcmeContext acme,
        IOrderContext orderContext,
        CancellationToken cancellationToken)
    {
        await runner.RunAuthorizationsAsync(order, orderContext, acme, issuer, cancellationToken);

        order.Status = CertificateOrderStatuses.Ready;
        order.Stage = CertificateOrderStages.ReadyToFinalize;
        var key = EnsureOrderKey(order, createIfMissing: true);
        await db.SaveChangesAsync(cancellationToken);

        await runner.FinalizeAsync(order, orderContext, key, cancellationToken);
        var fullPem = await runner.DownloadAsync(order, orderContext, key, cancellationToken);
        await CompleteAsync(certificate, issuer, order, key, fullPem, cancellationToken);
    }

    private async Task CompleteAsync(
        GatewayCertificate certificate,
        CertificateIssuer issuer,
        CertificateOrder order,
        IKey key,
        string fullPem,
        CancellationToken cancellationToken)
    {
        var certPem = PemUtil.CertificateOnly(fullPem);
        var keyPem = key.ToPem();
        using var leaf = X509Certificate2.CreateFromPem(certPem);
        var now = clock.UtcNow;

        certificate.Pairs = CertificateMaterialJson.Serialize(
        [
            new CertificateMaterial(
                certPem,
                protector.ProtectCertificateKey(keyPem),
                GatewaySecretProtector.Fingerprint(keyPem)),
        ]);
        certificate.Snis = [.. order.Domains];
        certificate.Status = CertificateStatuses.Issued;
        certificate.NotBefore = leaf.NotBefore.ToUniversalTime();
        certificate.ExpiresAt = leaf.NotAfter.ToUniversalTime();
        certificate.LastIssuedAt = now;
        certificate.RenewalFailures = 0;
        certificate.LastError = null;
        certificate.UpdatedAt = now;

        order.Status = CertificateOrderStatuses.Completed;
        order.Stage = CertificateOrderStages.Completed;
        order.CompletedAt = now;
        order.CertificateKeyCiphertext = null;
        order.LastError = null;
        order.UpdatedAt = now;

        await db.SaveChangesAsync(cancellationToken);

        try
        {
            await systemReleases.CreateAsync(certificate, keyPem, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            certificate.Status = CertificateStatuses.SyncFailed;
            certificate.LastError = Truncate($"证书已签发，但系统发布未创建：{ex.Message}");
            certificate.UpdatedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            await WriteAuditAsync("gateway.certificate.sync_failed", certificate, ex.Message, cancellationToken);
            await runner.CleanupAsync(order, issuer, cancellationToken);
            return;
        }

        await WriteAuditAsync(
            order.Renewal ? "gateway.certificate.renewed" : "gateway.certificate.issued",
            certificate,
            null,
            cancellationToken);

        await runner.CleanupAsync(order, issuer, cancellationToken);
    }

    private async Task FailOrderAsync(
        GatewayCertificate certificate,
        CertificateOrder order,
        CertificateIssuer issuer,
        string error,
        bool recreate,
        CancellationToken cancellationToken)
    {
        await runner.CleanupAsync(order, issuer, cancellationToken);

        var now = clock.UtcNow;
        order.Status = CertificateOrderStatuses.Failed;
        order.Stage = CertificateOrderStages.Failed;
        order.LastError = Truncate(error);
        order.CompletedAt = now;
        order.CertificateKeyCiphertext = null;
        order.UpdatedAt = now;

        certificate.Status = certificate.Pairs == "[]"
            ? CertificateStatuses.Failed
            : CertificateStatuses.Issued;
        certificate.RenewalFailures++;
        certificate.LastError = Truncate(error);
        certificate.LastAttemptAt = now;
        certificate.UpdatedAt = now;

        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.certificate.issue_failed", certificate, error, cancellationToken);

        if (!recreate || certificate.RenewalFailures > 5)
        {
            return;
        }

        var deploymentActive = await db.GatewayDeployments.AnyAsync(
            x => x.Id == certificate.DeploymentId && x.DeletedAt == null,
            cancellationToken);

        if (deploymentActive)
        {
            issuanceQueue.EnqueueAfterCurrent(certificate.Id, renewal: order.Renewal);
        }
    }

    private async Task FailCertificateAsync(
        GatewayCertificate certificate,
        string error,
        CancellationToken cancellationToken)
    {
        certificate.Status = certificate.Pairs == "[]"
            ? CertificateStatuses.Failed
            : CertificateStatuses.Issued;
        certificate.RenewalFailures++;
        certificate.LastError = Truncate(error);
        certificate.LastAttemptAt = clock.UtcNow;
        certificate.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.certificate.issue_failed", certificate, error, cancellationToken);
    }

    private async Task RecordTransientFailureAsync(
        GatewayCertificate certificate,
        CertificateOrder order,
        string error,
        CancellationToken cancellationToken)
    {
        if (!CertificateOrderStatuses.IsActive(order.Status))
        {
            logger.LogWarning(
                "ACME 订单 {OrderId} 已结束（{Status}），忽略后续异常：{Error}",
                order.Id,
                order.Status,
                error);
            return;
        }

        var now = clock.UtcNow;
        order.LastError = Truncate(error);
        order.LastPolledAt = now;
        order.UpdatedAt = now;

        certificate.Status = CertificateStatuses.Issuing;
        certificate.RenewalFailures++;
        certificate.LastError = Truncate(error);
        certificate.LastAttemptAt = now;
        certificate.UpdatedAt = now;

        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("gateway.certificate.issue_failed", certificate, error, cancellationToken);
    }

    /// <summary>读取 ARI 建议续期窗口；CA 不支持或读取失败时返回 null，由提前天数回退。</summary>
    public async Task<DateTimeOffset?> GetAriRenewalStartAsync(
        Guid certificateId,
        CancellationToken cancellationToken)
    {
        var certificate = await db.GatewayCertificates
            .Include(x => x.AcmeIssuer)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == certificateId, cancellationToken);

        if (certificate?.AcmeIssuer is not { } issuer)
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
            var session = contexts.Load(issuer);
            var chain = new CertificateChain(material.Cert);
            var certificateAriId = chain.GetRenewalInfoCertificateId();
            var info = await session.Context.GetRenewalInfo(certificateAriId);

            return info.SuggestedWindow.Start;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "证书 {CertificateId} 的 ARI 不可用，回退到提前天数。", certificateId);
            return null;
        }
    }

    private async Task<CertificateOrder?> FindActiveOrderAsync(
        Guid certificateId,
        CancellationToken cancellationToken)
        => await db.CertificateOrders
            .Where(x => x.CertificateId == certificateId
                        && (x.Status == CertificateOrderStatuses.Pending
                            || x.Status == CertificateOrderStatuses.Ready
                            || x.Status == CertificateOrderStatuses.Processing
                            || x.Status == CertificateOrderStatuses.Valid))
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    private IKey EnsureOrderKey(CertificateOrder order, bool createIfMissing)
    {
        if (!string.IsNullOrWhiteSpace(order.CertificateKeyCiphertext))
        {
            return KeyFactory.FromPem(
                protector.UnprotectCertificateKey(order.CertificateKeyCiphertext));
        }

        if (!createIfMissing)
        {
            throw BusinessErrorException.Conflict(
                "acme_order_key_missing",
                "ACME 订单缺少待用证书私钥，无法继续。");
        }

        var key = KeyFactory.NewKey(KeyAlgorithm.RS256);
        order.CertificateKeyCiphertext = protector.ProtectCertificateKey(key.ToPem());
        order.UpdatedAt = clock.UtcNow;
        return key;
    }

    private IKey LoadOrderKey(CertificateOrder order) => EnsureOrderKey(order, createIfMissing: false);

    private async Task PersistAccountKeyIfCreatedAsync(
        CertificateIssuer issuer,
        AcmeSession session,
        CancellationToken cancellationToken)
    {
        if (!session.AccountKeyCreated)
        {
            return;
        }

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

    private static bool IsTerminal(Exception ex)
        => ex is BusinessErrorException business
           && business.Code is "acme_order_invalid"
               or "acme_order_url_missing"
               or "acme_account_missing"
               or "acme_authorization_invalid"
               or "acme_challenge_invalid"
               or "acme_order_key_missing"
               or "acme_domains_missing";

    private static bool ShouldRecreate(Exception ex)
        => ex is BusinessErrorException business
           && business.Code is "acme_order_invalid"
               or "acme_order_url_missing"
               or "acme_account_missing"
               or "acme_order_key_missing";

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

    /// <summary>
    /// 证书级数据库 advisory lock：连接保持到签发结束，跨进程互斥。
    /// 拿不到锁说明其他实例正在处理同一证书，本轮直接跳过。
    /// </summary>
    private sealed class IssuanceLease(NpgsqlConnection connection, long key) : IAsyncDisposable
    {
        public static async Task<IssuanceLease?> TryAcquireAsync(
            NpgsqlDataSource dataSource,
            Guid certificateId,
            CancellationToken cancellationToken)
        {
            var connection = await dataSource.OpenConnectionAsync(cancellationToken);

            try
            {
                var hash = SHA256.HashData(certificateId.ToByteArray());
                var key = BitConverter.ToInt64(hash, 0);

                await using var command = new NpgsqlCommand("SELECT pg_try_advisory_lock(@key)", connection);
                command.Parameters.AddWithValue("key", key);
                var acquired = await command.ExecuteScalarAsync(cancellationToken) is true;

                if (!acquired)
                {
                    await connection.DisposeAsync();
                    return null;
                }

                return new IssuanceLease(connection, key);
            }
            catch
            {
                await connection.DisposeAsync();
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var command = new NpgsqlCommand("SELECT pg_advisory_unlock(@key)", connection);
                command.Parameters.AddWithValue("key", key);
                await command.ExecuteNonQueryAsync();
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }
    }
}
