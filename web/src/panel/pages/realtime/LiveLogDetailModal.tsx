import type { LiveLogEntry } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

function pickString(row: LiveLogEntry, keys: string[]): string | null {
  for (const key of keys) {
    const val = row[key];
    if (typeof val === "string" && val.trim()) return val.trim();
    if (typeof val === "number" && Number.isFinite(val)) return String(val);
  }
  return null;
}

export function LiveLogDetailModal({
  entry,
  onClose,
  onFilterIp,
  onOpenTrace,
}: {
  entry: LiveLogEntry;
  onClose: () => void;
  onFilterIp: (ip: string) => void;
  onOpenTrace?: (traceId: string) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const time = pickString(entry, ["_time", "occurred_at", "timestamp"]) ?? "—";
  const source = pickString(entry, ["source"]) ?? "—";
  const status = pickString(entry, ["status", "level"]) ?? "—";
  const clientIp = pickString(entry, ["client_ip", "remote_addr", "clientIp"]);
  const method = pickString(entry, ["method", "request_method"]);
  const path = pickString(entry, ["path", "request_path", "uri"]);
  const route = pickString(entry, ["route_name", "route_id", "route"]);
  const latency = pickString(entry, ["latency_ms", "upstream_latency_ms", "duration_ms"]);
  const traceId = pickString(entry, ["trace_id", "traceId", "request_id", "requestId"]);
  const formattedJson = JSON.stringify(entry, null, 2);

  return (
    <Modal
      title={t("liveObserve.logs.detail.title")}
      wide
      onClose={onClose}
      footer={(
        <>
          {clientIp ? (
            <Button
              variant="secondary"
              onClick={() => {
                onFilterIp(clientIp);
                onClose();
              }}
            >
              {t("liveObserve.logs.detail.filterIp")} ({clientIp})
            </Button>
          ) : null}
          {traceId && onOpenTrace ? (
            <Button
              variant="secondary"
              onClick={() => {
                onOpenTrace(traceId);
                onClose();
              }}
            >
              {t("liveObserve.logs.detail.openTrace")}
            </Button>
          ) : null}
          <Button
            variant="secondary"
            onClick={() => {
              void navigator.clipboard?.writeText(formattedJson);
              notify("success", t("liveObserve.logs.detail.copied"));
            }}
          >
            {t("liveObserve.logs.detail.copyJson")}
          </Button>
          <Button variant="primary" onClick={onClose}>{t("common.close")}</Button>
        </>
      )}
    >
      <div className="f-stack">
        <dl className="f-meta">
          <div><dt>{t("liveObserve.logs.detail.time")}</dt><dd className="mono">{time}</dd></div>
          <div><dt>{t("liveObserve.logs.detail.source")}</dt><dd className="mono">{source}</dd></div>
          <div><dt>{t("liveObserve.logs.detail.status")}</dt><dd className="mono">{status}</dd></div>
          <div><dt>{t("liveObserve.logs.detail.clientIp")}</dt><dd className="mono">{clientIp ?? "—"}</dd></div>
          <div><dt>{t("liveObserve.logs.detail.request")}</dt><dd className="mono">{method || path ? `${method ?? ""} ${path ?? ""}`.trim() : "—"}</dd></div>
          <div><dt>{t("liveObserve.logs.detail.route")}</dt><dd className="mono">{route ?? "—"}</dd></div>
          <div><dt>{t("liveObserve.logs.detail.latency")}</dt><dd className="mono">{latency ? `${latency} ms` : "—"}</dd></div>
          <div><dt>{t("liveObserve.logs.detail.traceId")}</dt><dd className="mono">{traceId ?? "—"}</dd></div>
        </dl>
        <div>
          <p className="f-field__hint">{t("liveObserve.logs.detail.raw")}</p>
          <pre className="live-log-json mono">{formattedJson}</pre>
        </div>
      </div>
    </Modal>
  );
}
