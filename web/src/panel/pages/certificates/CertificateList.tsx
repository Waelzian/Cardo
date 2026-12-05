import { ChevronRight } from "lucide-react";
import type { Certificate } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import {
  certificateBadgeStatus,
  certificateSourceLabel,
  certificateStatusLabel,
  daysUntil,
  formatDate,
} from "./certificateFormat";

export function CertificateList({
  rows,
  onSelect,
}: {
  rows: Certificate[];
  onSelect: (id: string) => void;
}) {
  const { t, lang } = useI18n();

  if (rows.length === 0) {
    return (
      <EmptyState
        title={t("certificates.empty")}
        description={t("certificates.emptyHint")}
      />
    );
  }

  const columns: ResourceColumn<Certificate>[] = [
    {
      key: "name",
      label: t("certificates.table.name"),
      rowHeader: true,
      cell: (certificate) => (
        <div className="workspace-record">
          <button
            type="button"
            className="workspace-record-link"
            onClick={() => onSelect(certificate.id)}
          >
            {certificate.name}
            <ChevronRight size={16} aria-hidden="true" />
          </button>
          <small className="mono">{certificate.id.slice(0, 8)}</small>
        </div>
      ),
    },
    {
      key: "source",
      label: t("certificates.table.source"),
      cell: (certificate) => (
        <StatusBadge>{certificateSourceLabel(certificate.source, t)}</StatusBadge>
      ),
    },
    {
      key: "status",
      label: t("certificates.table.status"),
      cell: (certificate) => (
        <StatusBadge tone={certificateBadgeStatus(certificate.status)}>
          {certificateStatusLabel(certificate.status, t)}
        </StatusBadge>
      ),
    },
    {
      key: "expires",
      label: t("certificates.table.expires"),
      cell: (certificate) => {
        const days = daysUntil(certificate.expiresAt);
        return (
          <span>
            {formatDate(certificate.expiresAt, lang)}
            {days !== null ? <small className="f-muted"> · {days}d</small> : null}
          </span>
        );
      },
    },
    {
      key: "version",
      label: t("certificates.table.version"),
      cell: (certificate) => <span className="mono">v{certificate.materialVersion}</span>,
    },
    {
      key: "bindings",
      label: t("certificates.table.bindings"),
      cell: (certificate) =>
        certificate.bindings.length === 0 ? (
          "—"
        ) : (
          <span>
            {certificate.bindings.length}
            {certificate.bindings.some((binding) => binding.status === "failed") ? (
              <small className="f-muted"> · failed</small>
            ) : null}
          </span>
        ),
    },
  ];

  return (
    <ResourceTable
      caption={t("certificates.title")}
      rows={rows}
      columns={columns}
      rowKey={(certificate) => certificate.id}
    />
  );
}
