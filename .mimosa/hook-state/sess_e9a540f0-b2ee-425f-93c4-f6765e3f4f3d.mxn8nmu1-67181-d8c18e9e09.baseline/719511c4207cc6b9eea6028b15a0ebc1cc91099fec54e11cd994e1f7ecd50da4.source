import type { ReleaseStep } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { shortHash, useGatewayLabels } from "../shared/gatewayFormat";

export function ReleaseStepsTable({ steps }: { steps: ReleaseStep[] }) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();

  if (steps.length === 0) {
    return <p className="f-notice">{t("gateway.releases.detail.noChanges")}</p>;
  }

  const columns: ResourceColumn<ReleaseStep>[] = [
    {
      key: "sequence",
      label: "#",
      rowHeader: true,
      cell: (step) => <span className="mono">{step.sequence}</span>,
    },
    { key: "phase", label: t("gateway.releases.detail.phase"), cell: (step) => labels.phase(step.phase) },
    { key: "action", label: t("gateway.releases.detail.action"), cell: (step) => labels.stepAction(step.action) },
    {
      key: "resource",
      label: t("gateway.releases.detail.resource"),
      cell: (step) => (
        <span className="workspace-record">
          {step.kind ?? "—"}
          <small className="mono">{shortHash(step.resourceId, 12)}</small>
        </span>
      ),
    },
    {
      key: "http",
      label: t("gateway.releases.detail.http"),
      cell: (step) => step.httpStatus ?? "—",
    },
    {
      key: "compensation",
      label: t("gateway.releases.detail.compensation"),
      cell: (step) => labels.compensation(step.compensationStatus),
    },
    {
      key: "error",
      label: t("gateway.releases.detail.error"),
      cell: (step) => step.error ?? "—",
    },
    {
      key: "started",
      label: t("gateway.releases.detail.started"),
      cell: (step) => formatDateTime(step.startedAt, lang),
    },
    {
      key: "completed",
      label: t("gateway.releases.detail.completed"),
      cell: (step) => formatDateTime(step.completedAt, lang),
    },
  ];

  return (
    <ResourceTable
      caption={t("gateway.releases.detail.steps")}
      rows={steps}
      columns={columns}
      rowKey={(step) => step.id}
    />
  );
}
