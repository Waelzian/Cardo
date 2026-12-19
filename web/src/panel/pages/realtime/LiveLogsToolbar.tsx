import { Pause, Play, RefreshCw, Trash2 } from "lucide-react";
import type { LiveLogSource } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { FACETS, SOURCES, type LogFacet } from "./liveLogsHelpers";

type Props = {
  source: LiveLogSource;
  onSourceChange: (source: LiveLogSource) => void;
  minutes: number;
  onMinutesChange: (minutes: number) => void;
  draft: string;
  onDraftChange: (value: string) => void;
  gatewayDraft: string;
  onGatewayDraftChange: (value: string) => void;
  clientIpDraft: string;
  onClientIpDraftChange: (value: string) => void;
  traceIdDraft: string;
  onTraceIdDraftChange: (value: string) => void;
  facet: LogFacet;
  onFacetChange: (facet: LogFacet) => void;
  loading: boolean;
  live: boolean;
  hidden: boolean;
  count: number;
  onApply: () => void;
  onToggleLive: () => void;
  onClear: () => void;
};

export function LiveLogsToolbar(props: Props) {
  const { t } = useI18n();

  return (
    <>
      <div className="live-obs-toolbar">
        <div className="live-obs-pills" role="group">
          {SOURCES.map((item) => (
            <button
              key={item.key}
              type="button"
              className="live-obs-pill"
              aria-pressed={props.source === item.key}
              onClick={() => props.onSourceChange(item.key)}
            >
              {t(item.labelKey)}
            </button>
          ))}
        </div>

        <Select
          className="live-obs-select"
          aria-label={t("liveObserve.logs.window")}
          value={props.minutes}
          onChange={(e) => props.onMinutesChange(Number(e.target.value))}
        >
          <option value={15}>15m</option>
          <option value={60}>1h</option>
          <option value={360}>6h</option>
          <option value={1440}>24h</option>
        </Select>

        <Input
          className="live-obs-input"
          value={props.draft}
          onChange={(e) => props.onDraftChange(e.target.value)}
          onKeyDown={(e) => { if (e.key === "Enter") props.onApply(); }}
          placeholder={t("liveObserve.logs.searchPlaceholder")}
        />
        <Input
          className="live-obs-input"
          style={{ maxWidth: 160, minWidth: 120 }}
          value={props.gatewayDraft}
          onChange={(e) => props.onGatewayDraftChange(e.target.value)}
          onKeyDown={(e) => { if (e.key === "Enter") props.onApply(); }}
          placeholder={t("liveObserve.logs.filter.gateway")}
        />
        <Input
          className="live-obs-input"
          style={{ maxWidth: 150, minWidth: 120 }}
          value={props.clientIpDraft}
          onChange={(e) => props.onClientIpDraftChange(e.target.value)}
          onKeyDown={(e) => { if (e.key === "Enter") props.onApply(); }}
          placeholder={t("liveObserve.logs.filter.clientIp")}
        />
        <Input
          className="live-obs-input"
          style={{ maxWidth: 170, minWidth: 120 }}
          value={props.traceIdDraft}
          onChange={(e) => props.onTraceIdDraftChange(e.target.value)}
          onKeyDown={(e) => { if (e.key === "Enter") props.onApply(); }}
          placeholder={t("liveObserve.logs.filter.traceId")}
        />

        <Button size="small" onClick={props.onApply} disabled={props.loading}>
          <RefreshCw size={14} aria-hidden="true" />
          {t("liveObserve.logs.refresh")}
        </Button>
        <Button size="small" onClick={props.onToggleLive}>
          {props.live ? <Pause size={14} aria-hidden="true" /> : <Play size={14} aria-hidden="true" />}
          {props.live ? t("liveObserve.logs.togglePause") : t("liveObserve.logs.toggleLive")}
        </Button>
        <Button size="small" onClick={props.onClear}>
          <Trash2 size={14} aria-hidden="true" />
          {t("liveObserve.logs.clear")}
        </Button>
      </div>

      <div className="live-obs-subbar">
        <div className="live-obs-pills" role="group">
          {FACETS.map((item) => (
            <button
              key={item.key}
              type="button"
              className="live-obs-pill"
              aria-pressed={props.facet === item.key}
              onClick={() => props.onFacetChange(item.key)}
            >
              {t(item.labelKey)}
            </button>
          ))}
        </div>
        <span className="live-obs-meta">
          <i className={`live-obs-live-dot${props.live && !props.hidden ? " live-obs-live-dot--on" : ""}`} aria-hidden="true" />
          {props.live && !props.hidden ? t("liveObserve.logs.streaming") : t("liveObserve.logs.paused")} ·{" "}
          {t("liveObserve.logs.count", { count: props.count })}
        </span>
      </div>
    </>
  );
}
