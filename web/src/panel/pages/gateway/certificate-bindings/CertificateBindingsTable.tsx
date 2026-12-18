import type { GatewayCertificateBinding } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import {
  bindingBadgeStatus,
  bindingStatusLabel,
  formatDate,
} from "@/panel/pages/certificates/certificateFormat";

export function CertificateBindingsTable({
  rows,
  canWrite,
  onEdit,
  onDetach,
}: {
  rows: GatewayCertificateBinding[];
  canWrite: boolean;
  onEdit: (binding: GatewayCertificateBinding) => void;
  onDetach: (binding: GatewayCertificateBinding) => void;
}) {
  const { t, lang } = useI18n();
  const columns: ResourceColumn<GatewayCertificateBinding>[] = [
    {
      key: "name",
      label: t("certificates.form.bindingName"),
      rowHeader: true,
      cell: (binding) => (
        <span>
          {binding.name}
          <small className="f-muted mono"> · {binding.certificateName}</small>
        </span>
      ),
    },
    {
      key: "usage",
      label: t("certificates.binding.usage"),
      cell: (binding) => <StatusBadge>{binding.usage}</StatusBadge>,
    },
    {
      key: "status",
      label: t("certificates.binding.status"),
      cell: (binding) => (
        <StatusBadge tone={bindingBadgeStatus(binding.status)}>
          {bindingStatusLabel(binding.status, t)}
        </StatusBadge>
      ),
    },
    {
      key: "version",
      label: t("certificates.binding.appliedVersion"),
      cell: (binding) => (
        <span className="mono">{binding.appliedMaterialVersion} / {binding.materialVersion}</span>
      ),
    },
    {
      key: "expires",
      label: t("certificates.table.expires"),
      cell: (binding) => formatDate(binding.certificateExpiresAt, lang),
    },
    {
      key: "error",
      label: t("certificates.binding.lastError"),
      cell: (binding) => binding.lastError ?? "—",
    },
    ...(canWrite
      ? [{
          key: "actions",
          label: "",
          cell: (binding: GatewayCertificateBinding) => (
            <span className="workspace-inline-actions">
              <Button size="small" variant="quiet" onClick={() => onEdit(binding)}>
                {t("common.edit")}
              </Button>
              <Button size="small" variant="quiet" onClick={() => onDetach(binding)}>
                {t("certificates.detach")}
              </Button>
            </span>
          ),
        } as ResourceColumn<GatewayCertificateBinding>]
      : []),
  ];

  return (
    <ResourceTable
      caption={t("certificates.detail.bindings")}
      rows={rows}
      columns={columns}
      rowKey={(binding) => binding.id}
    />
  );
}
