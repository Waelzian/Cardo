import { useNavigate, useSearchParams } from "react-router-dom";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { LiveLogsPane } from "./LiveLogsPane";
import { NetworkTrafficPane } from "./NetworkTrafficPane";
import { TraceExplorerPane } from "./TraceExplorerPane";
import "./LiveObservePage.css";

export type ObserveSection = "logs" | "traces" | "traffic";

export function ObserveSectionPage({ section }: { section: ObserveSection }) {
  const { t } = useI18n();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const initialQuery = searchParams.get("q") ?? "";
  const initialTraceId = searchParams.get("trace") ?? "";

  const heading = section === "logs"
    ? { title: t("liveObserve.logs.title"), description: t("liveObserve.logs.subtitle") }
    : section === "traces"
      ? { title: t("liveObserve.traces.title"), description: t("liveObserve.traces.subtitle") }
      : { title: t("networkTraffic.title"), description: t("networkTraffic.subtitle") };

  return (
    <div className="workspace-page live-obs-page">
      <WorkspaceHeading title={heading.title} description={heading.description} />
      <div className="live-obs-panel">
        {section === "logs" ? (
          <LiveLogsPane
            initialQuery={initialQuery}
            onOpenTrace={(id) => navigate(`/observe/traces?trace=${encodeURIComponent(id)}`)}
          />
        ) : section === "traces" ? (
          <TraceExplorerPane initialTraceId={initialTraceId} />
        ) : (
          <NetworkTrafficPane />
        )}
      </div>
    </div>
  );
}

/** 兼容导出：默认展示日志检索视图。 */
export function LiveObservePage() {
  return <ObserveSectionPage section="logs" />;
}
