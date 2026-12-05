import { useQuery } from "@tanstack/react-query";
import { Globe2, Map as MapIcon } from "lucide-react";
import { lazy, Suspense, useMemo, useState } from "react";
import { realtimeMapApi } from "@/panel/api";
import { useSession } from "@/panel/hooks/panelSession";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { hasPermission } from "@/shared/lib/permissions";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { RealtimeMapStatus } from "@/shared/api/types";
import { AttackFeed } from "./AttackFeed";
import { BlockIpDialog } from "./BlockIpDialog";
import { formatClock, formatPercent, formatRate } from "./mapTheme";
import { useRealtimeMapStream, type RealtimeAttackEntry } from "./useRealtimeMapStream";
import "./RealtimeMapPage.css";

const MapCanvas = lazy(() => import("./MapCanvas"));

type View = "world" | "china";

function ConnectionBadge({ state }: { state: ReturnType<typeof useRealtimeMapStream>["connection"] }) {
  const { t } = useI18n();
  return (
    <span className={`rtm-connection rtm-connection--${state}`} role="status" aria-label={t("realtime.aria.connection")}>
      <span className="rtm-connection__dot" aria-hidden="true" />
      {t(`realtime.connection.${state}`)}
    </span>
  );
}

export function RealtimeMapPage() {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const [view, setView] = useState<View>("world");
  const [selected, setSelected] = useState<RealtimeAttackEntry | null>(null);

  const status = useQuery<RealtimeMapStatus>({
    queryKey: ["realtime-map-status"],
    queryFn: realtimeMapApi.status,
    refetchInterval: 15_000,
    staleTime: 10_000,
  });

  const enabled = status.data?.enabled !== false;
  const realtime = useRealtimeMapStream(enabled);
  const canWrite = hasPermission(user, "gateway.write");
  const geo = status.data?.geo;
  const geoMissing = Boolean(status.data) && Boolean(geo) && !geo?.available;
  const disabled = status.data?.enabled === false;
  const blockRate = realtime.summary.totalQps > 0
    ? realtime.summary.blockedQps / realtime.summary.totalQps
    : 0;
  const activeSources = useMemo(
    () => new Set(realtime.arcs.map((arc) => arc.srcIp)).size,
    [realtime.arcs],
  );
  const updatedAt = realtime.lastFrameAt
    ? formatClock(Math.floor(realtime.lastFrameAt / 1000), lang)
    : null;

  return (
    <div className="rtm-page" data-theme="night">
      <WorkspaceHeading
        title={t("realtime.title")}
        description={t("realtime.subtitle")}
        status={<ConnectionBadge state={realtime.connection} />}
        actions={
          <div className="rtm-view" role="group" aria-label={t("realtime.aria.view")}>
            <button
              type="button"
              className="rtm-view__option"
              aria-pressed={view === "world"}
              onClick={() => setView("world")}
            >
              <Globe2 size={15} aria-hidden="true" />
              {t("realtime.view.world")}
            </button>
            <button
              type="button"
              className="rtm-view__option"
              aria-pressed={view === "china"}
              onClick={() => setView("china")}
            >
              <MapIcon size={15} aria-hidden="true" />
              {t("realtime.view.china")}
            </button>
          </div>
        }
      />

      {disabled ? <p className="rtm-banner rtm-banner--error" role="alert">{t("realtime.status.disabled")}</p> : null}
      {geoMissing ? (
        <p className="rtm-banner rtm-banner--warn" role="alert">
          {t("realtime.status.geoMissing", { error: geo?.error ?? "" })}
        </p>
      ) : null}
      {realtime.degraded ? (
        <p className="rtm-banner rtm-banner--warn" role="status">{t("realtime.status.degraded")}</p>
      ) : null}

      <section className="rtm-summary" aria-label={t("realtime.summary.label")}>
        <div className="rtm-summary__cell">
          <span className="rtm-summary__label">
            {t("realtime.summary.totalQps")}
            {realtime.sampled ? <span className="rtm-badge">{t("realtime.sampling.badge")}</span> : null}
          </span>
          <strong className="rtm-summary__value">{formatRate(realtime.summary.totalQps)}</strong>
        </div>
        <div className="rtm-summary__cell">
          <span className="rtm-summary__label">{t("realtime.summary.blockedQps")}</span>
          <strong className="rtm-summary__value rtm-summary__value--attack">
            {formatRate(realtime.summary.blockedQps)}
          </strong>
        </div>
        <div className="rtm-summary__cell">
          <span className="rtm-summary__label">{t("realtime.summary.blockRate")}</span>
          <strong className="rtm-summary__value">{formatPercent(blockRate)}</strong>
        </div>
        <div className="rtm-summary__cell">
          <span className="rtm-summary__label">{t("realtime.summary.activeSources")}</span>
          <strong className="rtm-summary__value">{activeSources}</strong>
        </div>
      </section>

      <div className="rtm-body">
        <section className="rtm-stage" aria-label={t("realtime.aria.map")}>
          <Suspense fallback={<p className="rtm-map__state" role="status">{t("realtime.map.loading")}</p>}>
            <MapCanvas view={view} arcs={realtime.arcs} />
          </Suspense>

          {realtime.arcs.length === 0 && realtime.connection === "connected" && !geoMissing ? (
            <p className="rtm-map__empty">{t("realtime.map.empty")}</p>
          ) : null}

          <div className="rtm-legend" aria-hidden="true">
            <span><i className="rtm-legend__line rtm-legend__line--normal" />{t("realtime.legend.normal")}</span>
            <span><i className="rtm-legend__line rtm-legend__line--attack" />{t("realtime.legend.attack")}</span>
            <span className="rtm-legend__hint">{t("realtime.map.hint")}</span>
          </div>
        </section>

        <AttackFeed attacks={realtime.attacks} canWrite={canWrite} onBlock={setSelected} />
      </div>

      <footer className="rtm-footer">
        <span>{t("realtime.footer.note")}</span>
        <span className="rtm-footer__meta">
          {updatedAt ? <span>{t("realtime.status.updatedAt", { time: updatedAt })}</span> : null}
          {realtime.summary.unresolved > 0 ? (
            <span>{t("realtime.summary.unresolved", { count: realtime.summary.unresolved })}</span>
          ) : null}
          {geo?.provider ? <span>{t("realtime.footer.source", { provider: geo.provider })}</span> : null}
          <span>{t("realtime.footer.privacy")}</span>
        </span>
      </footer>

      <BlockIpDialog attack={selected} onClose={() => setSelected(null)} />
    </div>
  );
}
