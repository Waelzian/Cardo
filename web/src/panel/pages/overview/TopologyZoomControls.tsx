import type { ReactFlowInstance } from "@xyflow/react";
import { Maximize, ZoomIn, ZoomOut } from "lucide-react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { TopologyEdge, TopologyNode } from "./topologyTypes";

export function TopologyZoomControls({
  flowRef,
}: {
  flowRef: { current: ReactFlowInstance<TopologyNode, TopologyEdge> | null };
}) {
  const { t } = useI18n();

  return (
    <div className="overview-topology__zoom" role="group" aria-label={t("overview.topology.viewControls")}>
      <button
        type="button"
        aria-label={t("overview.topology.zoomIn")}
        title={t("overview.topology.zoomIn")}
        onClick={() => flowRef.current?.zoomIn({ duration: 160 })}
      >
        <ZoomIn size={14} aria-hidden="true" />
      </button>
      <button
        type="button"
        aria-label={t("overview.topology.zoomOut")}
        title={t("overview.topology.zoomOut")}
        onClick={() => flowRef.current?.zoomOut({ duration: 160 })}
      >
        <ZoomOut size={14} aria-hidden="true" />
      </button>
      <button
        type="button"
        aria-label={t("overview.topology.zoomFit")}
        title={t("overview.topology.zoomFit")}
        onClick={() => flowRef.current?.fitView({ padding: 0.1, maxZoom: 1, duration: 200 })}
      >
        <Maximize size={14} aria-hidden="true" />
      </button>
    </div>
  );
}
