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

public sealed partial class AcmeCertificateService
{
    private async Task ResumeAsync(
        Certificate certificate,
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
        Certificate certificate,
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
        Certificate certificate,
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
                CertificateSecretProtector.Fingerprint(keyPem)),
        ]);
        certificate.MaterialVersion++;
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

        await WriteAuditAsync(
            order.Renewal ? "certificate.renewed" : "certificate.issued",
            certificate,
            null,
            cancellationToken);

        await DispatchIssuedAsync(certificate, cancellationToken);
        await runner.CleanupAsync(order, issuer, cancellationToken);
    }

    private async Task DispatchIssuedAsync(
        Certificate certificate,
        CancellationToken cancellationToken)
    {
        foreach (var target in targets)
        {
            try
            {
                await target.OnIssuedAsync(certificate.Id, certificate.MaterialVersion, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // 推送失败不回退证书状态；目标侧 binding 会记录 failed/blocked 并重试。
                logger.LogWarning(
                    ex,
                    "证书 {CertificateId} 已签发，但目标 {TargetType} 推送通知失败。",
                    certificate.Id,
                    target.TargetType);
            }
        }
    }
}
