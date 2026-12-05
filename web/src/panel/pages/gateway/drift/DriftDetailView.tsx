import { ArrowLeft } from "lucide-react";
import type { DriftItem, DriftReport } from "@/shared/api/types";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { GatewayStatusBadge } from "../shared/GatewayBadges";
import { shortHash, useGatewayLabels } from "../shared/gatewayFormat";

const itemTone: Record<string, "warning" | "info" | "danger" | "neutral"> = {
  missing: "warning",
  modified: "info",
  orphan: "danger",
};

export function DriftDetailView({
  report,
  canPublish,
  canDisposition,
  externalNotice,
  reconciling,
  onBack,
  onReconcile,
  onFix,
  onAccept,
  onIgnore,
  onDeleteOrphan,
}: {
  report: DriftReport;
  canPublish: boolean;
  canDisposition: boolean;
  externalNotice: string | null;
  reconciling: boolean;
  onBack: () => void;
  onReconcile: () => void;
  onFix: (item: DriftItem) => void;
  onAccept: (item: DriftItem) => void;
  onIgnore: (item: DriftItem) => void;
  onDeleteOrphan: (item: DriftItem) => void;
}) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();
  const status = labels.drift(report.status);
  const open = report.status === "open";

  return (
    <article>
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />{t("gateway.drift.backToList")}
      </Button>
      <WorkspaceHeading
        title={report.summary ?? report.id.slice(0, 8)}
        description={report.convergenceState === "converged"
          ? t("gateway.releases.status.converged")
          : t("gateway.drift.convergence.pending")}
        status={<GatewayStatusBadge status={status.status}>{status.label}</GatewayStatusBadge>}
        actions={canPublish && open && (
          <Button variant="primary" onClick={onReconcile} busy={reconciling}>
            {reconciling ? t("gateway.drift.reconciling") : t("gateway.drift.reconcile")}
          </Button>
        )}
      />

      {externalNotice ? <p className="f-notice" role="note">{externalNotice}</p> : null}

      <dl className="f-meta">
        <div><dt>{t("gateway.drift.table.items")}</dt><dd>{report.items.length}</dd></div>
        <div><dt>{t("gateway.drift.release")}</dt><dd className="mono">{report.releaseId?.slice(0, 8) ?? "—"}</dd></div>
        <div><dt>{t("gateway.drift.table.detected")}</dt><dd>{formatDateTime(report.detectedAt, lang)}</dd></div>
        <div><dt>{t("gateway.drift.status.resolved")}</dt><dd>{formatDateTime(report.resolvedAt, lang)}</dd></div>
      </dl>

      <WorkspaceSection title={t("gateway.drift.table.items")}>
        {report.items.length === 0 ? <p>{t("gateway.drift.noDriftHint")}</p> : (
          <ul className="workspace-list">
            {report.items.map((item) => (
              <li key={`${item.kind}-${item.resourceId}-${item.type}`}>
                <span>
                  <StatusBadge tone={itemTone[item.type] ?? "neutral"}>{labels.itemType(item.type)}</StatusBadge>{" "}
                  <span className="mono">{item.kind} · {item.resourceId.slice(0, 12)}</span>
                  <small className="mono">{shortHash(item.expectedHash)} → {shortHash(item.observedHash)}</small>
                </span>
                {open && (canPublish || canDisposition) ? (
                  <span className="workspace-inline-actions">
                    {canPublish ? (
                      item.type === "orphan" ? (
                        <Button size="small" variant="danger" onClick={() => onDeleteOrphan(item)}>
                          {t("gateway.drift.action.deleteOrphan")}
                        </Button>
                      ) : (
                        <Button size="small" variant="secondary" onClick={() => onFix(item)}>
                          {t("gateway.drift.action.fix")}
                        </Button>
                      )
                    ) : null}
                    {canDisposition ? (
                      <>
                        <Button size="small" variant="quiet" onClick={() => onAccept(item)}>
                          {t("gateway.drift.action.accept")}
                        </Button>
                        <Button size="small" variant="quiet" onClick={() => onIgnore(item)}>
                          {t("gateway.drift.action.ignore")}
                        </Button>
                      </>
                    ) : null}
                  </span>
                ) : null}
              </li>
            ))}
          </ul>
        )}
      </WorkspaceSection>
    </article>
  );
}
