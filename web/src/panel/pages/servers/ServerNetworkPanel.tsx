import { ChevronDown, ChevronRight } from "lucide-react";
import { useState } from "react";
import type { Server } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Tag } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { extractNetworkFacts, type DiscoveredInterface } from "./serverCapabilities";

const VIRTUAL_IFACE_PATTERN = /^(lo|docker\d*|br-|veth|virbr|cni|flannel|calico|kube-)/i;

function isVirtualInterface(name: string): boolean {
  return VIRTUAL_IFACE_PATTERN.test(name);
}

export function ServerNetworkPanel({ server }: { server: Server }) {
  const { t } = useI18n();
  const [showVirtual, setShowVirtual] = useState(false);
  const facts = extractNetworkFacts(server);
  if (!facts || facts.interfaces.length === 0) {
    return null;
  }

  const primary: DiscoveredInterface[] = [];
  const virtual: DiscoveredInterface[] = [];
  for (const iface of facts.interfaces) {
    if (isVirtualInterface(iface.name)) {
      virtual.push(iface);
    } else {
      primary.push(iface);
    }
  }

  const visible = showVirtual ? [...primary, ...virtual] : primary;

  return (
    <div className="servers-nic-block">
      <div className="servers-nic-block__head">
        <h3>{t("servers.network.discovered")}</h3>
        {virtual.length > 0 ? (
          <Button
            size="small"
            variant="quiet"
            onClick={() => setShowVirtual((current) => !current)}
          >
            {showVirtual ? <ChevronDown size={14} aria-hidden="true" /> : <ChevronRight size={14} aria-hidden="true" />}
            {t(showVirtual ? "servers.network.hideVirtual" : "servers.network.showVirtual", {
              count: virtual.length,
            })}
          </Button>
        ) : null}
      </div>

      {visible.length > 0 ? (
        <div className="servers-nic-grid" role="list">
          {visible.map((iface) => (
            <div key={`${iface.name}-${iface.ip}`} className="servers-nic-item" role="listitem">
              <div className="servers-nic-item__meta">
                <span className="servers-mono">{iface.name}</span>
                <Tag tone={iface.scope === "public" ? "accent" : iface.scope === "tunnel" ? "info" : "neutral"}>
                  {t(`servers.network.scope.${iface.scope}`)}
                </Tag>
              </div>
              <span className="servers-nic-item__ip servers-mono" title={iface.ip}>{iface.ip}</span>
            </div>
          ))}
        </div>
      ) : null}
    </div>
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
