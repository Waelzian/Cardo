import { useState } from "react";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { FocusTabs, type FocusTabItem } from "@/shared/components/ui/FocusTabs";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { LiveLogsPane } from "./LiveLogsPane";
import { TraceExplorerPane } from "./TraceExplorerPane";
import "./LiveObservePage.css";

type LiveTab = "logs" | "traces";

export function LiveObservePage() {
  const { t } = useI18n();
  const [tab, setTab] = useState<LiveTab>("logs");

  const tabs: readonly FocusTabItem<LiveTab>[] = [
    { key: "logs", label: t("liveObserve.tabs.logs") },
    { key: "traces", label: t("liveObserve.tabs.traces") },
  ];

  return (
    <div className="workspace-page">
      <WorkspaceHeading title={t("liveObserve.title")} description={t("liveObserve.subtitle")} />
      <FocusTabs items={tabs} value={tab} onChange={setTab} ariaLabel={t("liveObserve.title")} />
      <div style={{ marginTop: "16px" }}>
        {tab === "logs" ? <LiveLogsPane /> : <TraceExplorerPane />}
      </div>
    </div>
  );
}
