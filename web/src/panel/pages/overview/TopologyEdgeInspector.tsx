import { useEffect, useRef } from "react";
import { X } from "lucide-react";
import type { MessageKey } from "@/shared/i18n/messages";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import type { TopologyEdge, TopologyTone } from "./topologyTypes";
import "./TopologyInspector.css";

const TONE: Record<TopologyTone, "success" | "warning" | "danger" | "neutral"> = {
  ok: "success",
  warn: "warning",
  danger: "danger",
  idle: "neutral",
};

export function TopologyEdgeInspector({
  edge,
  sourceTitle,
  targetTitle,
  onClose,
}: {
  edge: TopologyEdge;
  sourceTitle: string;
  targetTitle: string;
  onClose: () => void;
}) {
  const { t } = useI18n();
  const closeRef = useRef<HTMLButtonElement>(null);
  const data = edge.data;

  useEffect(() => {
    closeRef.current?.focus();
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape") onClose();
    };
    document.addEventListener("keydown", onKeyDown);
    return () => document.removeEventListener("keydown", onKeyDown);
  }, [onClose]);

  if (!data) {
    return null;
  }

  const relationKey = `overview.topology.edgeKind.${data.relationKey}` as MessageKey;
  const hasTraffic = data.relationKey === "ingressGateway" || data.relationKey === "more";

  return (
    <aside className="topo-inspector topo-edge-inspector" data-tone={data.tone} aria-label={t("overview.topology.edgeInspector")}>
      <header className="topo-inspector__head">
        <div className="topo-inspector__title">
          <span className="topo-inspector__kind">{t("overview.topology.edgeSelected")}</span>
          <h3>{t(relationKey)}</h3>
        </div>
        <button
          ref={closeRef}
          type="button"
          className="topo-inspector__close"
          aria-label={t("overview.topology.closeEdgeInspector")}
          title={t("overview.topology.closeEdgeInspector")}
          onClick={onClose}
        >
          <X size={14} aria-hidden="true" />
        </button>
      </header>
      <p className="topo-inspector__subtitle">{t("overview.topology.edgeHint")}</p>
      <dl className="topo-inspector__details">
        <div>
          <dt>{t("overview.topology.edgeSource")}</dt>
          <dd>{sourceTitle}</dd>
        </div>
        <div>
          <dt>{t("overview.topology.edgeTarget")}</dt>
          <dd>{targetTitle}</dd>
        </div>
        <div>
          <dt>{t("overview.topology.edgeRelation")}</dt>
          <dd>{t(relationKey)}</dd>
        </div>
        {data.label && hasTraffic ? (
          <div>
            <dt>{t("overview.topology.edgeTraffic")}</dt>
            <dd className="is-mono">{data.label}</dd>
          </div>
        ) : null}
        {data.channel ? (
          <div>
            <dt>{t("overview.topology.edgeChannel")}</dt>
            <dd><StatusBadge tone="info">{data.channel}</StatusBadge></dd>
          </div>
        ) : null}
        {data.active ? (
          <div>
            <dt>{t("overview.topology.status")}</dt>
            <dd><StatusBadge tone={TONE[data.tone]} live>{t("overview.topology.edgeActive")}</StatusBadge></dd>
          </div>
        ) : null}
      </dl>
    </aside>
  );
}
