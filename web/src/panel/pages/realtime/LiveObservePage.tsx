import { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { FocusTabs, type FocusTabItem } from "@/shared/components/ui/FocusTabs";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { LiveLogsPane } from "./LiveLogsPane";
import { NetworkTrafficPane } from "./NetworkTrafficPane";
import { TraceExplorerPane } from "./TraceExplorerPane";
import "./LiveObservePage.css";

type LiveTab = "logs" | "traces" | "traffic";

function parseTab(raw: string | null): LiveTab {
  if (raw === "traces" || raw === "traffic") return raw;
  return "logs";
}

export function LiveObservePage() {
  const { t } = useI18n();
  const [searchParams] = useSearchParams();
  const [tab, setTab] = useState<LiveTab>(() => parseTab(searchParams.get("tab")));
  const [traceId, setTraceId] = useState(() => searchParams.get("trace") ?? "");
  const initialQuery = searchParams.get("q") ?? "";

  useEffect(() => {
    const paramTab = searchParams.get("tab");
    if (paramTab === "logs" || paramTab === "traces" || paramTab === "traffic") {
      setTab(paramTab);
    }
    const paramTrace = searchParams.get("trace");
    if (paramTrace) {
      setTraceId(paramTrace);
    }
  }, [searchParams]);

  const tabs: readonly FocusTabItem<LiveTab>[] = [
    { key: "logs", label: t("liveObserve.tabs.logs") },
    { key: "traces", label: t("liveObserve.tabs.traces") },
    { key: "traffic", label: t("liveObserve.tabs.traffic") },
  ];

  return (
    <div className="workspace-page live-obs-page">
      <WorkspaceHeading title={t("liveObserve.title")} description={t("liveObserve.subtitle")} />
      <FocusTabs items={tabs} value={tab} onChange={setTab} ariaLabel={t("liveObserve.title")} />
      <div className="live-obs-panel" style={{ marginTop: "16px" }}>
        {tab === "logs" ? (
          <LiveLogsPane
            initialQuery={initialQuery}
            onOpenTrace={(id) => {
              setTraceId(id);
              setTab("traces");
            }}
          />
        ) : tab === "traces" ? (
          <TraceExplorerPane initialTraceId={traceId} />
        ) : (
          <NetworkTrafficPane />
        )}
      </div>
    </div>
  );
}
