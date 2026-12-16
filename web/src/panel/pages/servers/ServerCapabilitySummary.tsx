import type { Server } from "@/shared/api/types";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import { reasonLabel, remediationLabel } from "../gateway/shared/capabilityReason";
import { SERVER_CAPABILITIES, serverAgentCapabilities } from "./serverCapabilities";

/** 服务器能力摘要：优先展示代理上报的结构化原因码与探测事实。 */
export function ServerCapabilitySummary({ server }: { server: Server }) {
  const { t } = useI18n();
  const capabilities = serverAgentCapabilities(server.agent);
  const manifest = server.agent?.capabilityManifest ?? null;
  const entries = new Map((manifest?.capabilities ?? []).map((entry) => [entry.name, entry]));
  const reported = Boolean(server.agent && (manifest || capabilities.length > 0));
  const missing = SERVER_CAPABILITIES.filter((item) => !capabilities.includes(item));

  return (
    <section className="servers-note" aria-label={t("servers.capabilities.title")}>
      <strong>{t("servers.capabilities.title")}</strong>
      {!reported ? (
        <div className="servers-capability-list">
          <span className="servers-capability-chip is-missing">{t("servers.status.unknown")}</span>
        </div>
      ) : (
        <div className="servers-capability-list">
          {SERVER_CAPABILITIES.filter((item) => capabilities.includes(item)).map((item) => (
            <span key={item} className="servers-capability-chip is-ok">{item}</span>
          ))}
          {missing.map((item) => {
            const entry = entries.get(item);
            const reason = entry?.reasonCode || "capability_unavailable";
            const detail = entry?.reasonDetail?.trim();
            const label = reason === "capability_unavailable"
              ? reasonLabel(t, reason)
              : `${reason}${detail ? ` · ${detail}` : ""}`;
            const fix = remediationLabel(t, reason);
            const observed = manifest ? ` · ${manifest.observedAt}` : "";
            return (
              <span
                key={item}
                className="servers-capability-chip is-missing"
                title={`${item} · ${reason}${detail ? ` · ${detail}` : ""}${fix ? ` · ${fix}` : ""}${observed}`}
              >
                {item} · {label}
              </span>
            );
          })}
        </div>
      )}
      {reported && missing.length > 0 ? (
        <p className="f-field__hint">
          {t(`gateway.capability.remediation.capability_unavailable` as MessageKey)}
        </p>
      ) : null}
    </section>
  );
}
