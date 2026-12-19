import { ArrowUpRight, CheckCircle2, CircleOff } from "lucide-react";
import { Link } from "react-router-dom";
import type { GatewayRoute, UpstreamCluster } from "@/shared/api/types";
import { StatusBadge, Tag } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { MetaRow, StageHeader } from "./RoutePipelineParts";

function DestinationWeight({ weight, total }: { weight: number; total: number }) {
  const percent = total > 0 ? Math.max(0, Math.round((weight / total) * 100)) : 0;
  return (
    <div className="routes-weight-bar" aria-label={`${percent}%`}>
      <i style={{ inlineSize: `${percent}%` }} />
    </div>
  );
}

export function RouteUpstreamStage({
  route,
  cluster,
  clusterNames,
  loading,
  failed,
}: {
  route: GatewayRoute;
  cluster: UpstreamCluster | null;
  clusterNames: Map<string, string>;
  loading: boolean;
  failed: boolean;
}) {
  const { t } = useI18n();
  const destinations = cluster?.destinations ?? [];
  const destinationTotal = destinations.reduce((sum, item) => sum + Math.max(0, item.weight), 0);
  const splitRules = route.trafficSplit.rules;

  return (
    <article className="routes-pipeline-stage">
      <StageHeader
        step="04"
        title={t("gateway.routes.pipeline.upstream")}
        kicker={t("gateway.routes.pipeline.upstreamKicker")}
      />
      {route.upstreamClusterName ? (
        <div className="routes-pipeline-upstream-head">
          <strong>{route.upstreamClusterName}</strong>
          <StatusBadge tone="info">{t("gateway.routes.pipeline.primaryWeight")}</StatusBadge>
        </div>
      ) : (
        <p className="f-field__hint">{t("gateway.routes.pipeline.noUpstream")}</p>
      )}

      {loading ? <p className="f-field__hint">{t("gateway.routes.pipeline.loadingUpstream")}</p> : null}
      {failed ? <p className="f-form-error" role="status">{t("gateway.routes.pipeline.upstreamLoadFailed")}</p> : null}

      {cluster ? (
        <>
          <dl className="routes-pipeline-meta">
            <MetaRow label={t("gateway.routes.pipeline.scheme")}>
              <Tag mono>{cluster.scheme.toUpperCase()}</Tag>
            </MetaRow>
            <MetaRow label={t("gateway.routes.pipeline.lbType")}>
              <Tag>{cluster.lbType}</Tag>
            </MetaRow>
            <MetaRow label={t("gateway.routes.pipeline.timeout")}>
              <span className="mono">
                {t("gateway.routes.pipeline.timeoutValue", {
                  connect: cluster.connectTimeout,
                  send: cluster.sendTimeout,
                  read: cluster.readTimeout,
                })}
              </span>
            </MetaRow>
            <MetaRow label={t("gateway.routes.pipeline.healthCheck")}>
              <Tag tone={cluster.healthCheckEnabled ? "accent" : "neutral"}>
                {t(cluster.healthCheckEnabled
                  ? "gateway.routes.pipeline.healthOn"
                  : "gateway.routes.pipeline.healthOff")}
              </Tag>
            </MetaRow>
          </dl>

          <div className="routes-pipeline-subhead">
            <span>{t("gateway.routes.pipeline.destinations", { count: destinations.length })}</span>
            {cluster.healthCheckEnabled ? <CheckCircle2 size={14} aria-hidden="true" /> : <CircleOff size={14} aria-hidden="true" />}
          </div>
          {destinations.length === 0 ? (
            <p className="f-field__hint">{t("gateway.routes.pipeline.noDestinations")}</p>
          ) : (
            <ul className="routes-destination-list">
              {destinations.map((destination) => (
                <li key={destination.id}>
                  <div className="routes-destination-list__line">
                    <code>{destination.host}:{destination.port}</code>
                    <span className="routes-destination-list__weight mono">
                      {t("gateway.routes.pipeline.weight")} {destination.weight}
                    </span>
                    {!destination.enabled ? (
                      <Tag>{t("gateway.routes.pipeline.disabledTarget")}</Tag>
                    ) : null}
                  </div>
                  <DestinationWeight weight={destination.weight} total={destinationTotal} />
                </li>
              ))}
            </ul>
          )}
        </>
      ) : null}

      {splitRules.length > 0 ? (
        <div className="routes-split-preview">
          <div className="routes-pipeline-subhead">
            <span>{t("gateway.routes.pipeline.splitRules", { count: splitRules.length })}</span>
          </div>
          {splitRules.map((rule, index) => {
            const total = rule.targets.reduce((sum, target) => sum + Math.max(0, target.weight), 0);
            return (
              <div className="routes-split-preview__rule" key={index}>
                <strong>{t("gateway.routes.pipeline.splitRule", { index: index + 1 })}</strong>
                {rule.conditions.length > 0 ? (
                  <div className="routes-pipeline-chips">
                    {rule.conditions.map((condition, conditionIndex) => (
                      <Tag key={conditionIndex} mono>
                        {`${condition.subject} ${condition.operator} ${condition.values.join(" ")}`}
                      </Tag>
                    ))}
                  </div>
                ) : null}
                <ul className="routes-destination-list">
                  {rule.targets.map((target) => (
                    <li key={target.clusterId}>
                      <div className="routes-destination-list__line">
                        <code>{clusterNames.get(target.clusterId) ?? target.clusterId.slice(0, 8)}</code>
                        <span className="routes-destination-list__weight mono">{target.weight}</span>
                      </div>
                      <DestinationWeight weight={target.weight} total={total} />
                    </li>
                  ))}
                </ul>
              </div>
            );
          })}
        </div>
      ) : null}

      <Link className="routes-pipeline-link" to="/gateway/upstreams">
        {t("gateway.routes.pipeline.openUpstream")}<ArrowUpRight size={14} aria-hidden="true" />
      </Link>
    </article>
  );
}
