import { Ban, ChevronsLeft, ChevronsRight, ScrollText } from "lucide-react";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatClock, reasonKey } from "./mapTheme";
import type { RealtimeAttackEntry } from "./useRealtimeMapStream";

export function AttackFeed({
  attacks,
  canWrite,
  onBlock,
  onInspectIp,
  collapsed = false,
  onToggle,
}: {
  attacks: RealtimeAttackEntry[];
  canWrite: boolean;
  onBlock: (attack: RealtimeAttackEntry) => void;
  onInspectIp?: (ip: string) => void;
  collapsed?: boolean;
  onToggle?: () => void;
}) {
  const { t, lang } = useI18n();

  return (
    <aside className={`rtm-feed${collapsed ? " rtm-feed--collapsed" : ""}`} aria-label={t("realtime.aria.feed")}>
      <header className="rtm-feed__head">
        <div className="rtm-feed__title">
          <h2>{t("realtime.feed.title")}</h2>
          <p>{t("realtime.feed.subtitle")}</p>
        </div>
        <div className="rtm-feed__tools">
          <span className="rtm-feed__count" aria-hidden="true">{attacks.length}</span>
          {onToggle ? (
            <button
              type="button"
              className="rtm-feed__toggle"
              aria-expanded={!collapsed}
              aria-label={collapsed ? t("realtime.hud.expandFeed") : t("realtime.hud.collapseFeed")}
              title={collapsed ? t("realtime.hud.expandFeed") : t("realtime.hud.collapseFeed")}
              onClick={onToggle}
            >
              {collapsed ? <ChevronsRight size={14} aria-hidden="true" /> : <ChevronsLeft size={14} aria-hidden="true" />}
            </button>
          ) : null}
        </div>
      </header>

      {collapsed ? null : attacks.length === 0 ? (
        <p className="rtm-feed__empty">{t("realtime.feed.empty")}</p>
      ) : (
        <ol className="rtm-feed__list">
          {attacks.map((attack) => {
            const key = `${attack.srcIp}|${attack.firstSeen}|${attack.rejectReason ?? ""}|${attack.samplePath ?? ""}`;
            const blocked = !canWrite || !attack.dstGatewayId;

            return (
              <li key={key} className="rtm-feed__item">
                <div className="rtm-feed__row">
                  <span className="rtm-feed__ip">{attack.srcIp}</span>
                  <span className="rtm-feed__time">{formatClock(attack.lastSeen, lang)}</span>
                </div>
                <p className="rtm-feed__place">
                  {attack.srcLabel}
                  {attack.srcIsPrivate ? (
                    <span className="rtm-feed__tag">{t("realtime.feed.private")}</span>
                  ) : null}
                </p>
                <p className="rtm-feed__dst">{attack.dstLabel}</p>

                <dl className="rtm-feed__meta">
                  <div>
                    <dt>{t("realtime.feed.reason")}</dt>
                    <dd>{t(reasonKey(attack.rejectReason))}</dd>
                  </div>
                  {attack.samplePath ? (
                    <div>
                      <dt>{t("realtime.feed.path")}</dt>
                      <dd className="rtm-mono">{attack.samplePath}</dd>
                    </div>
                  ) : null}
                </dl>

                <div className="rtm-feed__foot">
                  <span className="rtm-mono">
                    {t("realtime.feed.count", { count: attack.count })}
                  </span>
                  <div className="rtm-feed__actions">
                    {onInspectIp ? (
                      <Button
                        size="small"
                        variant="quiet"
                        onClick={() => onInspectIp(attack.srcIp)}
                      >
                        <ScrollText size={14} aria-hidden="true" />
                        {t("realtime.feed.logs")}
                      </Button>
                    ) : null}
                    <Button
                      size="small"
                      variant="quiet"
                      disabled={blocked}
                      title={
                        !attack.dstGatewayId
                          ? t("realtime.block.noGateway")
                          : !canWrite
                            ? t("realtime.block.noPermission")
                            : undefined
                      }
                      onClick={() => onBlock(attack)}
                    >
                      <Ban size={14} aria-hidden="true" />
                      {t("realtime.feed.block")}
                    </Button>
                  </div>
                </div>
              </li>
            );
          })}
        </ol>
      )}
    </aside>
  );
}
