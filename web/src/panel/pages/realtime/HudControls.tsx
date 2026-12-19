import { Activity, Globe2, Map as MapIcon, Maximize2, Minimize2, PanelsTopLeft, Radar } from "lucide-react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { RealtimeConnection } from "./useRealtimeMapStream";

export function ConnectionBadge({ state }: { state: RealtimeConnection }) {
  const { t } = useI18n();
  return (
    <span className={`rtm-connection rtm-connection--${state}`} role="status" aria-label={t("realtime.aria.connection")}>
      <span className="rtm-connection__dot" aria-hidden="true" />
      {t(`realtime.connection.${state}`)}
    </span>
  );
}

type View = "world" | "china";

type Props = {
  view: View;
  onViewChange: (view: View) => void;
  showGateways: boolean;
  onToggleGateways: () => void;
  showHud: boolean;
  onToggleHud: () => void;
  immersive: boolean;
  onToggleImmersive: () => void;
  onOpenObserve: () => void;
  connection: RealtimeConnection;
  gatewayOptions?: Array<{ id: string; name: string }>;
  gatewayId?: string;
  onGatewayChange?: (gatewayId: string) => void;
};

/** 地图右上角的浮层控制条；沉浸模式下依然保留，作为唯一退出入口。 */
export function HudControls({
  view,
  onViewChange,
  showGateways,
  onToggleGateways,
  showHud,
  onToggleHud,
  immersive,
  onToggleImmersive,
  onOpenObserve,
  connection,
  gatewayOptions = [],
  gatewayId = "",
  onGatewayChange,
}: Props) {
  const { t } = useI18n();

  return (
    <div className="rtm-hud rtm-hud--controls" role="toolbar" aria-label={t("realtime.hud.controls")}>
      <ConnectionBadge state={connection} />

      {onGatewayChange && gatewayOptions.length > 0 ? (
        <select
          className="rtm-hud__btn"
          aria-label={t("obs.table.gateway")}
          value={gatewayId}
          onChange={(e) => onGatewayChange(e.target.value)}
        >
          <option value="">{t("networkTraffic.scope.allNodes")}</option>
          {gatewayOptions.map((g) => (
            <option key={g.id} value={g.id}>{g.name}</option>
          ))}
        </select>
      ) : null}

      <div className="rtm-hud__group" role="group" aria-label={t("realtime.aria.view")}>
        <button
          type="button"
          className="rtm-hud__btn"
          aria-pressed={view === "world"}
          onClick={() => onViewChange("world")}
        >
          <Globe2 size={14} aria-hidden="true" />
          {t("realtime.view.world")}
        </button>
        <button
          type="button"
          className="rtm-hud__btn"
          aria-pressed={view === "china"}
          onClick={() => onViewChange("china")}
        >
          <MapIcon size={14} aria-hidden="true" />
          {t("realtime.view.china")}
        </button>
      </div>

      <button
        type="button"
        className="rtm-hud__btn"
        aria-pressed={showGateways}
        title={t("realtime.hud.gatewayHubs")}
        onClick={onToggleGateways}
      >
        <Radar size={14} aria-hidden="true" />
        {t("realtime.hud.gatewayHubs")}
      </button>

      <button
        type="button"
        className="rtm-hud__btn"
        aria-pressed={showHud}
        onClick={onToggleHud}
      >
        <PanelsTopLeft size={14} aria-hidden="true" />
        {showHud ? t("realtime.hud.hideHud") : t("realtime.hud.showHud")}
      </button>

      <button
        type="button"
        className="rtm-hud__btn"
        onClick={onOpenObserve}
      >
        <Activity size={14} aria-hidden="true" />
        {t("realtime.hud.openObserve")}
      </button>

      <button
        type="button"
        className="rtm-hud__btn rtm-hud__btn--primary"
        aria-pressed={immersive}
        onClick={onToggleImmersive}
      >
        {immersive ? <Minimize2 size={14} aria-hidden="true" /> : <Maximize2 size={14} aria-hidden="true" />}
        {immersive ? t("realtime.hud.exitImmersive") : t("realtime.hud.immersive")}
      </button>
    </div>
  );
}
