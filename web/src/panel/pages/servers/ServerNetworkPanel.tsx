import type { Server } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { extractNetworkFacts } from "./serverCapabilities";

export function ServerNetworkPanel({ server }: { server: Server }) {
  const { t } = useI18n();
  const facts = extractNetworkFacts(server);
  if (!facts || facts.interfaces.length === 0) {
    return null;
  }

  return (
    <section className="servers-note" aria-label={t("servers.network.discovered")}>
      <strong>{t("servers.network.discovered")}</strong>
      <div className="servers-capability-list">
        {facts.interfaces.map((iface) => (
          <span
            key={`${iface.name}-${iface.ip}`}
            className="servers-capability-chip is-ok mono"
          >
            {t(`servers.network.scope.${iface.scope}`)} · {iface.name}: {iface.ip}
          </span>
        ))}
      </div>
    </section>
  );
}

export function SuggestedIpChip({
  ip,
  current,
  onApply,
}: {
  ip?: string;
  current: string;
  onApply: (value: string) => void;
}) {
  const { t } = useI18n();
  if (!ip || ip === current.trim()) {
    return null;
  }

  return (
    <Button
      type="button"
      size="small"
      variant="quiet"
      onClick={() => onApply(ip)}
    >
      {t("servers.network.fill", { ip })}
    </Button>
  );
}
