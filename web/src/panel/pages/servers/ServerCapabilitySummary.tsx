import type { Server } from "@/shared/api/types";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import { reasonLabel, remediationLabel } from "../gateway/shared/capabilityReason";
import { SERVER_CAPABILITIES, serverAgentCapabilities } from "./serverCapabilities";

/** 服务器能力摘要：区分可见与可执行，并为缺失能力显示原因码和修复建议。 */
export function ServerCapabilitySummary({ server }: { server: Server }) {
  const { t } = useI18n();
  const capabilities = serverAgentCapabilities(server.agent);
  const missing = SERVER_CAPABILITIES.filter((item) => !capabilities.includes(item));

  return (
    <section className="servers-note" aria-label={t("servers.capabilities.title")}>
      <strong>{t("servers.capabilities.title")}</strong>
      <div className="servers-capability-list">
        {SERVER_CAPABILITIES.filter((item) => capabilities.includes(item)).map((item) => (
          <span key={item} className="servers-capability-chip is-ok">{item}</span>
        ))}
        {missing.map((item) => {
          const reason = "capability_unavailable";
          const label = reasonLabel(t, reason);
          const fix = remediationLabel(t, reason);
          return (
            <span
              key={item}
              className="servers-capability-chip is-missing"
              title={`${reason} · ${label} · ${fix}`}
            >
              {item} · {label}
            </span>
          );
        })}
      </div>
      {missing.length > 0 ? (
        <p className="f-field__hint">
          {t(`gateway.capability.remediation.capability_unavailable` as MessageKey)}
        </p>
      ) : null}
    </section>
  );
}
