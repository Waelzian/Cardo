import type { GatewayAuthReasonItem, GatewayRouteMetricItem } from "@/shared/api/types";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatMs, formatPct } from "../../realtime/trafficFormat";

export function GatewayTopRoutesPanel({
  routes,
  reasons,
}: {
  routes: GatewayRouteMetricItem[];
  reasons: GatewayAuthReasonItem[];
}) {
  const { t } = useI18n();

  return (
    <div className="obs-detail-grid">
      <section className="obs-chart-card">
        <h3>{t("obs.routes.title")}</h3>
        {routes.length === 0 ? (
          <EmptyState plain title={t("obs.routes.empty")} />
        ) : (
          <div className="obs-table-scroll">
            <table className="obs-mini-table">
              <thead>
                <tr>
                  <th>{t("obs.routes.route")}</th>
                  <th>{t("obs.routes.service")}</th>
                  <th>{t("obs.routes.qps")}</th>
                  <th>{t("obs.routes.errorRate")}</th>
                  <th>{t("obs.routes.p95")}</th>
                </tr>
              </thead>
              <tbody>
                {routes.map((row) => (
                  <tr key={`${row.route}|${row.service}`}>
                    <td className="mono obs-ellipsis" title={row.route}>{row.route}</td>
                    <td className="mono obs-ellipsis" title={row.service}>{row.service || "—"}</td>
                    <td className="mono">{row.qps.toFixed(2)}</td>
                    <td className="mono">{formatPct(row.errorRate)}</td>
                    <td className="mono">{formatMs(row.p95Ms)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      <section className="obs-chart-card">
        <h3>{t("obs.reasons.title")}</h3>
        {reasons.length === 0 ? (
          <EmptyState plain title={t("obs.reasons.empty")} />
        ) : (
          <div className="obs-table-scroll">
            <table className="obs-mini-table">
              <thead>
                <tr>
                  <th>{t("obs.reasons.reason")}</th>
                  <th>{t("obs.reasons.count")}</th>
                </tr>
              </thead>
              <tbody>
                {reasons.map((row) => (
                  <tr key={row.reason}>
                    <td className="mono">{row.reason}</td>
                    <td className="mono">{row.count.toLocaleString()}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  );
}
