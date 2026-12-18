using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Cardo.Certificates.Abstractions;
using Cardo.Certificates.Background;
using Cardo.Certificates.Infrastructure;
using Cardo.Certificates.Models;
using Cardo.Certificates.Security;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Certes;
using Certes.Acme;
using Certes.Acme.Resource;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cardo.Certificates.Services;

/// <summary>
/// ACME DNS-01 签发与续期。订单、DNS 记录与待用证书私钥在关键步骤后落库，
/// 控制面重启后按订单 URL 继续；超过 24 小时无进展则清理并重新下单。
/// 证书中心不感知网关部署，签发成功后只通知注册的推送目标。
/// </summary>
public sealed partial class AcmeCertificateService
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private readonly CardoDbContext db;
    private readonly NpgsqlDataSource dataSource;
    private readonly AcmeContextFactory contexts;
    private readonly AcmeOrderRunner runner;
    private readonly CertificateSecretProtector protector;
    private readonly IEnumerable<ICertificateTarget> targets;
    private readonly AcmeIssuanceQueue issuanceQueue;
    private readonly AuditEventWriter audit;
    private readonly IClock clock;
    private readonly ILogger<AcmeCertificateService> logger;

    public AcmeCertificateService(
        CardoDbContext db,
        NpgsqlDataSource dataSource,
        AcmeContextFactory contexts,
        AcmeOrderRunner runner,
        CertificateSecretProtector protector,
        IEnumerable<ICertificateTarget> targets,
        AcmeIssuanceQueue issuanceQueue,
        AuditEventWriter audit,
        IClock clock,
        ILogger<AcmeCertificateService> logger)
    {
        this.db = db;
        this.dataSource = dataSource;
        this.contexts = contexts;
        this.runner = runner;
        this.protector = protector;
        this.targets = targets;
        this.issuanceQueue = issuanceQueue;
        this.audit = audit;
        this.clock = clock;
        this.logger = logger;
    }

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
        var certificate = await db.Certificates
            .Include(x => x.AcmeIssuer)
            .FirstOrDefaultAsync(x => x.Id == certificateId, cancellationToken);

        if (certificate is null
            || certificate.Source != CertificateSources.Acme
            || certificate.AcmeIssuer is null)
        {
            return;
        }

        var issuer = certificate.AcmeIssuer;
        var order = await FindActiveOrderAsync(certificateId, cancellationToken);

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

            var domains = certificate.AcmeDomains
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (domains.Count == 0)
            {
                throw BusinessErrorException.Conflict(
                    "acme_domains_missing",
                    "ACME 证书没有可签发的域名。");
            }

            if (issuer.Provider == CertificateIssuerProviders.Http01)
            {
                CertificateIssuerService.EnsureNoHttp01Wildcard(domains);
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
                EnvironmentId = certificate.EnvironmentId,
                CertificateId = certificate.Id,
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
}
