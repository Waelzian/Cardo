using Cardo.Data.Entities;

namespace Cardo.Observability.Alerts;

/// <summary>证书关注状态判定；与证书中心展示口径保持一致，不复制私钥或材料。</summary>
public static class CertificateAlertRules
{
    public static (string? Status, string Severity)? Evaluate(
        Certificate certificate,
        DateTimeOffset now)
    {
        var warningDays = certificate.Source == CertificateSources.Acme && certificate.AcmeIssuer is not null
            ? certificate.AcmeIssuer.RenewalLeadDays
            : 30;

        if (certificate.ExpiresAt is { } expiredAt && expiredAt <= now)
        {
            return (CertificateStatuses.Expired, PlatformAlertSeverities.Critical);
        }

        if (certificate.Status == CertificateStatuses.Failed)
        {
            return (certificate.Status, PlatformAlertSeverities.Warning);
        }

        if (certificate.ExpiresAt is { } expiresAt && expiresAt <= now.AddDays(warningDays))
        {
            return (CertificateStatuses.Expiring, PlatformAlertSeverities.Warning);
        }

        return null;
    }
}
