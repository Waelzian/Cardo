import { ChevronRight } from "lucide-react";
import type { GatewayCertificate } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { GatewayStatusBadge } from "../shared/GatewayBadges";
import { useGatewayLabels } from "../shared/gatewayFormat";
import { certificateDaysLeft, certificateHosts, certificateStatus } from "./certificateFormat";

export function CertificatesTable({ rows, onSelect }: {
  rows: GatewayCertificate[];
  onSelect: (id: string) => void;
}) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();

  if (rows.length === 0) {
    return <EmptyState title={t("gateway.certificates.empty")} description={t("gateway.certificates.emptyHint")} />;
  }

  const columns: ResourceColumn<GatewayCertificate>[] = [
    {
      key: "name",
      label: t("common.name"),
      rowHeader: true,
      cell: (certificate) => (
        <div className="identity-record">
          <button type="button" className="identity-record-link" onClick={() => onSelect(certificate.id)}>
            {certificate.name}<ChevronRight size={16} aria-hidden="true" />
          </button>
          <small className="mono">{certificate.id.slice(0, 8)}</small>
        </div>
      ),
    },
    {
      key: "usage",
      label: t("gateway.certificates.table.usage"),
      cell: (certificate) => <StatusBadge>{labels.certificateUsage(certificate.usage)}</StatusBadge>,
    },
    {
      key: "source",
      label: t("gateway.certificates.table.source"),
      cell: (certificate) => <StatusBadge>{labels.certificateSource(certificate.source)}</StatusBadge>,
    },
    {
      key: "sni",
      label: "SNI",
      cell: (certificate) => certificateHosts(certificate.snis, certificate.acmeDomains),
    },
    {
      key: "expires",
      label: t("gateway.certificates.table.expires"),
      cell: (certificate) => {
        const days = certificateDaysLeft(certificate.expiresAt);
        return (
          <span>
            {formatDateTime(certificate.expiresAt, lang)}
            {days !== null ? (
              <small className="f-muted">
                {days < 0
                  ? t("gateway.certificates.expiredDays", { days: -days })
                  : t("gateway.certificates.remainingDays", { days })}
              </small>
            ) : null}
          </span>
        );
      },
    },
    {
      key: "status",
      label: t("common.status"),
      cell: (certificate) => {
        const status = certificateStatus(certificate.status);
        return <GatewayStatusBadge status={status.status}>{t(status.key)}</GatewayStatusBadge>;
      },
    },
  ];

  return <ResourceTable caption={t("gateway.certificates.title")} rows={rows} columns={columns}
    rowKey={(certificate) => certificate.id} />;
}
