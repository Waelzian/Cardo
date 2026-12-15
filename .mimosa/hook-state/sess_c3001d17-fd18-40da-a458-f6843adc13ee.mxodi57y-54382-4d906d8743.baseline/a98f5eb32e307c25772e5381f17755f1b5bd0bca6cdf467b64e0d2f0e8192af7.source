using Cardo.Data.Entities;

namespace Cardo.Certificates.Models;

/// <summary>
/// 证书生命周期的唯一口径：工作流状态取存储值，到期状态按当前时间实时计算。
/// 手工证书固定提前 30 天预警；ACME 证书跟随签发配置的续期提前天数。
/// 绑定推送状态不参与这里的有效状态。
/// </summary>
public static class CertificateLifecycle
{
    public const int ManualWarningDays = 30;

    public static int WarningDays(Certificate certificate)
        => certificate.Source == CertificateSources.Acme && certificate.AcmeIssuer is not null
            ? certificate.AcmeIssuer.RenewalLeadDays
            : ManualWarningDays;

    /// <summary>有效状态优先级：材料已过期 → pending/issuing → failed → expiring → issued。</summary>
    public static string EffectiveStatus(Certificate certificate, DateTimeOffset now)
    {
        if (certificate.ExpiresAt is { } expiresAt && expiresAt <= now)
        {
            return CertificateStatuses.Expired;
        }

        if (certificate.Status is CertificateStatuses.Pending or CertificateStatuses.Issuing)
        {
            return certificate.Status;
        }

        if (certificate.ExpiresAt is { } futureExpiry)
        {
            if (certificate.Status == CertificateStatuses.Failed)
            {
                return CertificateStatuses.Failed;
            }

            return futureExpiry <= now.AddDays(WarningDays(certificate))
                ? CertificateStatuses.Expiring
                : CertificateStatuses.Issued;
        }

        return certificate.Status == CertificateStatuses.Failed
            ? CertificateStatuses.Failed
            : CertificateStatuses.Issued;
    }

    public static DateTimeOffset? RenewalDueAt(Certificate certificate)
        => certificate.Source == CertificateSources.Acme
           && certificate.AutoRenew
           && certificate.ExpiresAt is { } expiresAt
            ? expiresAt.AddDays(-WarningDays(certificate))
            : null;

    public static int? RenewalLeadDays(Certificate certificate)
        => certificate.Source == CertificateSources.Acme ? WarningDays(certificate) : null;

    public static bool NeedsAttention(string status)
        => status is CertificateStatuses.Expiring
            or CertificateStatuses.Expired
            or CertificateStatuses.Failed;

    public static bool IsIssuanceInProgress(string status)
        => CertificateStatuses.IsIssuanceInProgress(status);

    /// <summary>材料是否存在且未过期；是否已进入某个目标由绑定状态决定。</summary>
    public static bool HasUsableMaterial(Certificate certificate, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(certificate.Pairs) || certificate.Pairs == "[]")
        {
            return false;
        }

        if (certificate.NotBefore is { } notBefore && notBefore > now)
        {
            return false;
        }

        var status = EffectiveStatus(certificate, now);
        return status is CertificateStatuses.Issued or CertificateStatuses.Expiring;
    }
}
