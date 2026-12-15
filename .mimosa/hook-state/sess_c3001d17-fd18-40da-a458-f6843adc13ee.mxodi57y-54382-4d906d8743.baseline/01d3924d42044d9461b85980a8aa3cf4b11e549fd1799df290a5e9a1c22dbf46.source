import type { SecurityAuditEvent } from "@/shared/api/types";
import { Modal } from "@/shared/components/ui/Modal";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { actorDetail, actorLabel, compactJson, coverageTone, eventLabel, resultTone, targetLabel, CATEGORY_KEYS, COVERAGE_KEYS, RESULT_KEYS, SOURCE_KEYS } from "./auditFormat";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import "./SecurityAuditPage.css";

export function AuditDetail({ event, onClose }: {
  event: SecurityAuditEvent;
  onClose: () => void;
}) {
  const { t, lang } = useI18n();

  return (
    <Modal
      title={t("audit.detail.title")}
      description={event.action}
      wide
      onClose={onClose}
      footer={<Button variant="quiet" onClick={onClose}>{t("audit.detail.close")}</Button>}
    >
      <dl className="audit-detail-grid">
        <div>
          <dt>{t("audit.detail.occurredAt")}</dt>
          <dd className="mono">{formatDateTime(event.occurredAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("audit.detail.source")}</dt>
          <dd>{eventLabel(t, SOURCE_KEYS, event.source)}</dd>
        </div>
        <div>
          <dt>{t("audit.detail.category")}</dt>
          <dd>{eventLabel(t, CATEGORY_KEYS, event.category)}</dd>
        </div>
        <div>
          <dt>{t("audit.detail.result")}</dt>
          <dd><StatusBadge tone={resultTone(event.result)}>
            {eventLabel(t, RESULT_KEYS, event.result)}
          </StatusBadge></dd>
        </div>
        <div>
          <dt>{t("audit.detail.actor")}</dt>
          <dd>{actorLabel(event)}{actorDetail(event) ? ` · ${actorDetail(event)}` : ""}</dd>
        </div>
        <div>
          <dt>{t("audit.detail.target")}</dt>
          <dd>{targetLabel(event)}</dd>
        </div>
        <div>
          <dt>{t("audit.detail.coverage")}</dt>
          <dd><StatusBadge tone={coverageTone(event.coverage)}>
            {eventLabel(t, COVERAGE_KEYS, event.coverage)}
          </StatusBadge></dd>
        </div>
        <div>
          <dt>{t("audit.detail.correlation")}</dt>
          <dd className="mono">{event.correlationId ?? "—"}</dd>
        </div>
      </dl>

      <section className="audit-detail-raw">
        <h3>{t("audit.detail.raw")}</h3>
        <pre>{compactJson(event.details)}</pre>
      </section>
    </Modal>
  );
}
