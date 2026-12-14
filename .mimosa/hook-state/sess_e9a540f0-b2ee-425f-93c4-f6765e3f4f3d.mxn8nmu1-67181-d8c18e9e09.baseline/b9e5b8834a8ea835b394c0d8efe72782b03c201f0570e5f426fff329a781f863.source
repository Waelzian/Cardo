import { ArrowRight } from "lucide-react";
import type { PlatformAlert } from "@/shared/api/types";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import {
  alertAuditQuery,
  alertStateLabel,
  severityLabel,
  severityTone,
} from "./observabilityFormat";
import "./ObservabilityPage.css";

export function AlertsPanel({ alerts, onViewAudit }: {
  alerts: PlatformAlert[];
  onViewAudit: (query: string) => void;
}) {
  const { t, lang } = useI18n();

  if (alerts.length === 0) {
    return <EmptyState title={t("obs.alerts.title")} description={t("obs.alerts.empty")} />;
  }

  return (
    <ul className="obs-alert-list">
      {alerts.map((alert) => (
        <li key={alert.id} className="obs-alert">
          <div className="obs-alert-main">
            <div className="obs-alert-meta">
              <StatusBadge tone={severityTone(alert.severity)}>
                {severityLabel(t, alert.severity)}
              </StatusBadge>
              <StatusBadge tone={alert.state === "firing" ? "warning" : "neutral"}>
                {alertStateLabel(t, alert.state)}
              </StatusBadge>
              <span className="obs-muted">{alert.kind}</span>
            </div>
            <strong>{alert.summary}</strong>
            <span className="obs-alert-subject">
              {t("obs.alerts.subject")}: {alert.subjectName ?? alert.subjectId}
              {" · "}
              {t("obs.alerts.started", { time: formatDateTime(alert.startedAt, lang) })}
            </span>
          </div>
          <button
            type="button"
            className="obs-alert-link"
            onClick={() => onViewAudit(alertAuditQuery(alert.detail))}
          >
            {t("obs.alerts.viewAudit")}
            <ArrowRight size={15} aria-hidden="true" />
          </button>
        </li>
      ))}
    </ul>
  );
}
