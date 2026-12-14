import type { CSSProperties } from "react";
import type { AppPackageSummary } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { appCategory, appIcon, categoryKey } from "./appMeta";

export function AppStoreGrid({ rows, canDeploy, onOpen, onDeploy }: {
  rows: AppPackageSummary[];
  canDeploy: boolean;
  onOpen: (id: string) => void;
  onDeploy: (id: string) => void;
}) {
  const { t } = useI18n();

  if (rows.length === 0) {
    return <EmptyState title={t("apps.empty")} description={t("apps.emptyHint")} illustration="apps" />;
  }

  return (
    <ul className="app-grid m-stagger">
      {rows.map((row, index) => {
        const category = appCategory(row.slug, row.name);

        return (
          // --m-i：卡片按 24ms 错帧进场，第 8 张起不再延迟。
          <li key={row.id} className="app-card" style={{ "--m-i": index } as CSSProperties}>
            <div className="app-card__top">
              <span className={`app-card__icon app-card__icon--${category}`}>{appIcon(category)}</span>
              <div className="app-card__identity">
                <button type="button" className="app-card__name" onClick={() => onOpen(row.id)}>
                  {row.name}
                </button>
                <span className="app-card__slug mono">{row.slug}</span>
              </div>
              <StatusBadge tone={row.system ? "warning" : "neutral"}>
                {t(row.system ? "apps.kind.system" : "apps.kind.regular")}
              </StatusBadge>
            </div>

            <p className="app-card__desc">{row.description ?? t("apps.card.noDescription")}</p>

            <dl className="app-card__meta">
              <div>
                <dt>{t("apps.table.version")}</dt>
                <dd className="mono">{row.currentVersion ?? "—"}</dd>
              </div>
              <div>
                <dt>{t("apps.card.category")}</dt>
                <dd>{t(categoryKey(category))}</dd>
              </div>
              <div>
                <dt>{t("apps.table.deployments")}</dt>
                <dd className="mono">{row.deploymentCount}</dd>
              </div>
            </dl>

            <div className="app-card__foot">
              <span className="app-card__source">
                {t(row.source === "builtin" ? "apps.source.builtin" : "apps.source.uploaded")}
              </span>
              <div className="app-card__actions">
                <Button size="small" variant="quiet" onClick={() => onOpen(row.id)}>
                  {t("apps.card.details")}
                </Button>
                {canDeploy ? (
                  <Button size="small" variant="primary" onClick={() => onDeploy(row.id)}>
                    {t("apps.card.deploy")}
                  </Button>
                ) : null}
              </div>
            </div>
          </li>
        );
      })}
    </ul>
  );
}
