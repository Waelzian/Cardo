import type { JaegerSpan } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function TraceSpanDrawer({
  span,
  serviceName,
  onClose,
}: {
  span: JaegerSpan;
  serviceName?: string;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const tags = span.tags ?? [];

  return (
    <Modal
      title={`${t("liveObserve.traces.spanDetail")} · ${span.operationName}`}
      wide
      onClose={onClose}
      footer={<Button variant="primary" onClick={onClose}>{t("common.close")}</Button>}
    >
      <div className="f-stack">
        <dl className="f-meta">
          <div><dt>{t("liveObserve.traces.process")}</dt><dd className="mono">{serviceName ?? "—"}</dd></div>
          <div><dt>Span ID</dt><dd className="mono">{span.spanID}</dd></div>
          <div><dt>{t("liveObserve.traces.colDuration")}</dt><dd className="mono">{(span.duration / 1000).toFixed(2)} ms</dd></div>
        </dl>
        <div>
          <p className="f-field__hint">{t("liveObserve.traces.tags")}</p>
          <pre className="live-log-json mono">
            {JSON.stringify(
              Object.fromEntries(tags.map((item) => [item.key, item.value])),
              null,
              2,
            )}
          </pre>
        </div>
      </div>
    </Modal>
  );
}
