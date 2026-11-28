using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Infrastructure;

/// <summary>
/// 证书生命周期的唯一口径：工作流状态取存储值，到期状态按当前时间实时计算。
/// 手工证书固定提前 30 天预警；ACME 证书跟随签发配置的续期提前天数。
/// </summary>
public static class CertificateLifecycle
{
    public const int ManualWarningDays = 30;

    /// <summary>预警窗口：ACME 取签发配置的提前天数，其余取 30 天。</summary>
    public static int WarningDays(GatewayCertificate certificate)
        => certificate.Source == CertificateSources.Acme && certificate.AcmeIssuer is not null
            ? certificate.AcmeIssuer.RenewalLeadDays
            : ManualWarningDays;

    /// <summary>
    /// 有效状态优先级：材料已过期 → pending/issuing/sync_pending → failed/sync_failed → expiring → issued。
    /// 旧材料已过期时，即使续期进行中或同步失败，也先显示已过期。
    /// </summary>
    public static string EffectiveStatus(GatewayCertificate certificate, DateTimeOffset now)
    {
        if (certificate.ExpiresAt is { } expiresAt && expiresAt <= now)
        {
            // 旧材料已过期时优先显示已过期，即使续期仍在进行或同步失败。
            return CertificateStatuses.Expired;
        }

        if (certificate.Status is CertificateStatuses.Pending
            or CertificateStatuses.Issuing
            or CertificateStatuses.SyncPending)
        {
            return certificate.Status;
        }

        if (certificate.ExpiresAt is { } futureExpiry)
        {
            if (certificate.Status is CertificateStatuses.Failed or CertificateStatuses.SyncFailed)
            {
                return certificate.Status;
            }

            return futureExpiry <= now.AddDays(WarningDays(certificate))
                ? CertificateStatuses.Expiring
                : CertificateStatuses.Issued;
        }

        return certificate.Status is CertificateStatuses.Failed or CertificateStatuses.SyncFailed
            ? certificate.Status
            : CertificateStatuses.Issued;
    }

    /// <summary>计划续期时间：仅 ACME 且开启自动续期时有值。</summary>
    public static DateTimeOffset? RenewalDueAt(GatewayCertificate certificate)
        => certificate.Source == CertificateSources.Acme
           && certificate.AutoRenew
           && certificate.ExpiresAt is { } expiresAt
            ? expiresAt.AddDays(-WarningDays(certificate))
            : null;

    public static int? RenewalLeadDays(GatewayCertificate certificate)
        => certificate.Source == CertificateSources.Acme ? WarningDays(certificate) : null;

    /// <summary>需要关注的状态，不含正常进行中的签发。</summary>
    public static bool NeedsAttention(string status)
        => status is CertificateStatuses.Expiring
            or CertificateStatuses.Expired
            or CertificateStatuses.Failed
            or CertificateStatuses.SyncFailed;

    public static bool IsIssuanceInProgress(string status)
        => status is CertificateStatuses.Pending or CertificateStatuses.Issuing;

    /// <summary>
    /// 能否作为接入规则的证书覆盖依据：材料存在、已生效、未过期，且已进入数据面
    /// （issued/expiring）。同步中的替换证书不能算作覆盖。
    /// </summary>
    public static bool IsCoverageEligible(GatewayCertificate certificate, DateTimeOffset now)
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
