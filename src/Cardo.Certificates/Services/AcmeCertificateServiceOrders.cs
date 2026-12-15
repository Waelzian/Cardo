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
    /// <summary>读取 ARI 建议续期窗口；CA 不支持或读取失败时返回 null，由提前天数回退。</summary>
    public async Task<DateTimeOffset?> GetAriRenewalStartAsync(
        Guid certificateId,
        CancellationToken cancellationToken)
    {
        var certificate = await db.Certificates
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
}
