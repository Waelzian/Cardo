import type { Server } from "@/shared/api/types";
import { Tag } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import { remediationLabel } from "../gateway/shared/capabilityReason";
import {
  SERVER_CAPABILITIES,
  capabilityReasonText,
  manifestEntry,
  serverAgentCapabilities,
} from "./serverCapabilities";

function capabilityLabel(t: (key: MessageKey) => string, name: string): string {
  const key = `servers.capability.${name}` as MessageKey;
  const translated = t(key);
  return translated === key ? name : translated;
}

/** 服务器能力摘要：展示本地化能力名称，缺失原因通过悬浮提示查看，避免长报错撑爆版面。 */
export function ServerCapabilitySummary({ server }: { server: Server }) {
  const { t } = useI18n();
  const capabilities = serverAgentCapabilities(server.agent);
  const manifest = server.agent?.capabilityManifest ?? null;
  const reported = Boolean(server.agent && (manifest || capabilities.length > 0));
  const missing = SERVER_CAPABILITIES.filter((item) => !capabilities.includes(item));

  return (
    <div className="servers-cap-block" aria-label={t("servers.capabilities.title")}>
      <h3>{t("servers.capabilities.title")}</h3>
      {!reported ? (
        <div className="servers-capability-list">
          <Tag>{t("servers.status.unknown")}</Tag>
        </div>
      ) : (
        <div className="servers-capability-list">
          {SERVER_CAPABILITIES.filter((item) => capabilities.includes(item)).map((item) => (
            <Tag key={item} tone="info">{capabilityLabel(t, item)}</Tag>
          ))}
          {missing.map((item) => {
            const entry = manifestEntry(server, item);
            const reason = entry?.reasonCode || "capability_unavailable";
            const detail = entry?.reasonDetail?.trim();
            const label = capabilityReasonText(t, server, item);
            const fix = remediationLabel(t, reason);
            const tooltip = [label, detail && !label.includes(detail) ? detail : "", fix].filter(Boolean).join(" · ");
            return (
              <span
                key={item}
                className="servers-capability-chip is-missing"
                title={tooltip}
              >
                {capabilityLabel(t, item)}
              </span>
            );
          })}
        </div>
      )}
      {reported && missing.length > 0 ? (
        <p className="f-field__hint">{t("servers.capabilities.missingHint")}</p>
      ) : null}
    </div>
  );
}
