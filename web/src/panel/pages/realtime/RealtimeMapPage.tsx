import { useQuery } from "@tanstack/react-query";
import { lazy, Suspense, useMemo, useState } from "react";
import { useNavigate } from "react-router-dom";
import { observabilityApi, realtimeMapApi } from "@/panel/api";
import { useSession } from "@/panel/hooks/panelSession";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { hasPermission } from "@/shared/lib/permissions";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { RealtimeMapStatus } from "@/shared/api/types";
import { AttackFeed } from "./AttackFeed";
import { BlockIpDialog } from "./BlockIpDialog";
import { HudControls } from "./HudControls";
import { HudKpiOverlay } from "./HudKpiOverlay";
import { HudTelemetryPanel } from "./HudTelemetryPanel";
import { formatClock } from "./mapTheme";
import { useImmersiveMode } from "./useImmersiveMode";
import { useRealtimeMapStream, type RealtimeAttackEntry } from "./useRealtimeMapStream";
import "./RealtimeMapPage.css";

const MapCanvas = lazy(() => import("./MapCanvas"));

type View = "world" | "china";

export function RealtimeMapPage() {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const navigate = useNavigate();
  const [view, setView] = useState<View>("world");
  const [showHud, setShowHud] = useState(true);
  const [showGateways, setShowGateways] = useState(true);
  const [feedCollapsed, setFeedCollapsed] = useState(false);
  const [selected, setSelected] = useState<RealtimeAttackEntry | null>(null);
  const [gatewayId, setGatewayId] = useState("");
  const { immersive, toggle: toggleImmersive } = useImmersiveMode();

  const status = useQuery<RealtimeMapStatus>({
    queryKey: ["realtime-map-status"],
    queryFn: realtimeMapApi.status,
    refetchInterval: 15_000,
    staleTime: 10_000,
  });

  const gwOverview = useQuery({
    queryKey: ["observability-overview"],
    queryFn: observabilityApi.overview,
    staleTime: 60_000,
  });

  const enabled = status.data?.enabled !== false;
  const realtime = useRealtimeMapStream(enabled, gatewayId || undefined);
  const gatewayOptions = useMemo(
    () => (gwOverview.data?.gateways ?? []).map((g) => ({ id: g.deploymentId, name: g.name })),
    [gwOverview.data?.gateways],
  );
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
  const showBanners = disabled || geoMissing || realtime.degraded;

  return (
    <div className={`rtm-page${immersive ? " rtm-page--immersive" : ""}`}>
      <WorkspaceHeading title={t("realtime.title")} description={t("realtime.subtitle")} />

      <section className="rtm-stage" data-theme="night" aria-label={t("realtime.aria.map")}>
        <Suspense fallback={<p className="rtm-map__state" role="status">{t("realtime.map.loading")}</p>}>
          <MapCanvas
            view={view}
            arcs={realtime.arcs}
            gateways={realtime.gateways}
            showGateways={showGateways}
          />
        </Suspense>

        {showBanners ? (
          <div className="rtm-banners">
            {disabled ? (
              <p className="rtm-banner rtm-banner--error" role="alert">{t("realtime.status.disabled")}</p>
            ) : null}
            {geoMissing ? (
              <p className="rtm-banner rtm-banner--warn" role="alert">
                {t("realtime.status.geoMissing", { error: geo?.error ?? "" })}
              </p>
            ) : null}
            {realtime.degraded ? (
              <p className="rtm-banner rtm-banner--warn" role="status">{t("realtime.status.degraded")}</p>
            ) : null}
          </div>
        ) : null}

        {realtime.arcs.length === 0 && realtime.connection === "connected" && !geoMissing ? (
          <p className="rtm-map__empty">{t("realtime.map.empty")}</p>
        ) : null}

        {showHud ? (
          <>
            <HudKpiOverlay
              summary={realtime.summary}
              history={realtime.history}
              activeSources={activeSources}
              gatewayCount={realtime.gateways.length}
              blockRate={blockRate}
              sampled={realtime.sampled}
              connection={realtime.connection}
              lastFrameAt={realtime.lastFrameAt}
            />
            <HudTelemetryPanel
              summary={realtime.summary}
              topRoutes={realtime.topRoutes}
              topIps={realtime.topIps}
            />
          </>
        ) : null}

        <HudControls
          view={view}
          onViewChange={setView}
          showGateways={showGateways}
          onToggleGateways={() => setShowGateways((previous) => !previous)}
          showHud={showHud}
          onToggleHud={() => setShowHud((previous) => !previous)}
          immersive={immersive}
          onToggleImmersive={toggleImmersive}
          onOpenObserve={() => navigate("/observe/logs")}
          connection={realtime.connection}
          gatewayOptions={gatewayOptions}
          gatewayId={gatewayId}
          onGatewayChange={setGatewayId}
        />

        <div className="rtm-legend" aria-hidden="true">
          <span><i className="rtm-legend__line rtm-legend__line--normal" />{t("realtime.legend.normal")}</span>
          <span><i className="rtm-legend__line rtm-legend__line--attack" />{t("realtime.legend.attack")}</span>
          {showGateways ? (
            <span><i className="rtm-legend__dot" />{t("realtime.hud.legendGateway")}</span>
          ) : null}
          <span className="rtm-legend__hint">{t("realtime.map.hint")}</span>
        </div>

        <AttackFeed
          attacks={realtime.attacks}
          canWrite={canWrite}
          onBlock={setSelected}
          onInspectIp={(ip) => navigate(`/observe/logs?q=${encodeURIComponent(ip)}`)}
          collapsed={feedCollapsed}
          onToggle={() => setFeedCollapsed((previous) => !previous)}
        />
      </section>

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
