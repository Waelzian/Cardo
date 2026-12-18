import { useI18n } from "@/shared/i18n/I18nProvider";
import type { RealtimeTrafficSummary } from "@/shared/api/types";
import { HudSparkline } from "./HudSparkline";
import { formatClock, formatPercent, formatRate } from "./mapTheme";
import { formatBps } from "./trafficFormat";
import type { RealtimeConnection, RealtimeHistoryPoint } from "./useRealtimeMapStream";

type Props = {
  summary: RealtimeTrafficSummary;
  history: RealtimeHistoryPoint[];
  activeSources: number;
  gatewayCount: number;
  blockRate: number;
  sampled: boolean;
  connection: RealtimeConnection;
  lastFrameAt: number | null;
};

export function HudKpiOverlay({
  summary,
  history,
  activeSources,
  gatewayCount,
  blockRate,
  sampled,
  connection,
  lastFrameAt,
}: Props) {
  const { t, lang } = useI18n();
  const updatedAt = lastFrameAt ? formatClock(Math.floor(lastFrameAt / 1000), lang) : null;
  const hasEbpf = (summary.bytesInPerSec ?? 0) > 0
    || (summary.bytesOutPerSec ?? 0) > 0
    || (summary.activeFlowCount ?? 0) > 0;

  return (
    <section className="rtm-hud rtm-hud--kpi" aria-label={t("realtime.summary.label")}>
      <div className="rtm-hud__live">
        <span className={`rtm-live-dot rtm-live-dot--${connection}`} aria-hidden="true" />
        <span className="rtm-hud__status">{t(`realtime.connection.${connection}`)}</span>
        {updatedAt ? <span className="rtm-hud__time">{updatedAt}</span> : null}
      </div>

      <div className="rtm-kpi__hero">
        <span className="rtm-kpi__value">{formatRate(summary.totalQps)}</span>
        <span className="rtm-kpi__unit">QPS</span>
        {sampled ? <span className="rtm-badge">{t("realtime.sampling.badge")}</span> : null}
      </div>

      <dl className="rtm-kpi__grid">
        <div>
          <dt>{t("realtime.summary.blockedQps")}</dt>
          <dd className="rtm-kpi__attack">{formatRate(summary.blockedQps)}</dd>
        </div>
        <div>
          <dt>{t("realtime.summary.blockRate")}</dt>
          <dd>{formatPercent(blockRate)}</dd>
        </div>
        <div>
          <dt>{t("realtime.summary.activeSources")}</dt>
          <dd>{activeSources}</dd>
        </div>
        <div>
          <dt>{t("realtime.hud.gatewayCount")}</dt>
          <dd>{gatewayCount}</dd>
        </div>
        {hasEbpf ? (
          <>
            <div>
              <dt>{t("realtime.summary.bandwidthIn")}</dt>
              <dd>{formatBps(summary.bytesInPerSec ?? 0)}</dd>
            </div>
            <div>
              <dt>{t("realtime.summary.bandwidthOut")}</dt>
              <dd>{formatBps(summary.bytesOutPerSec ?? 0)}</dd>
            </div>
          </>
        ) : null}
      </dl>

      <div className="rtm-spark">
        <div className="rtm-spark__head">
          <span>{t("realtime.hud.trend")}</span>
          <span className="rtm-spark__keys" aria-hidden="true">
            <i className="rtm-spark__key rtm-spark__key--total" />
            <i className="rtm-spark__key rtm-spark__key--blocked" />
          </span>
        </div>
        <HudSparkline history={history} />
      </div>
    </section>
  );
}
