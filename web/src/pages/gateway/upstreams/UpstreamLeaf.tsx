import type { Destination, UpstreamCluster } from "@/api/types";
import { DetailLeaf } from "@/components/layout/DetailLeaf";
import { StatusMark } from "@/components/ui/StatusMark";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { AdvancedPatchButton } from "../shared/AdvancedPatchButton";
import { useGatewayLabels } from "../shared/gatewayFormat";

export function UpstreamLeaf({
  cluster,
  canWrite,
  onEdit,
  onDelete,
  onAddDestination,
  onEditDestination,
  onDeleteDestination,
}: {
  cluster: UpstreamCluster;
  canWrite: boolean;
  onEdit: () => void;
  onDelete: () => void;
  onAddDestination: () => void;
  onEditDestination: (destination: Destination) => void;
  onDeleteDestination: (destination: Destination) => void;
}) {
  const { t, lang } = useI18n();
  const labels = useGatewayLabels();

  return (
    <DetailLeaf
      recordLabel={`${t("gateway.upstreams.leafRecord")} · ${cluster.id.slice(0, 8)}`}
      title={cluster.name}
      subtitle={`${cluster.scheme} · ${labels.lbType(cluster.lbType)} · ${labels.passHost(cluster.passHost)}`}
      footerLeft="gateway.upstream_clusters"
      footerRight={formatDateTime(cluster.updatedAt, lang)}
    >
      <dl className="leaf-meta">
        <div>
          <dt>{t("gateway.upstreams.form.timeouts")}</dt>
          <dd className="tnum">
            {cluster.connectTimeout} / {cluster.sendTimeout} / {cluster.readTimeout}
          </dd>
        </div>
        <div>
          <dt>{t("gateway.upstreams.form.retries")}</dt>
          <dd className="tnum">{cluster.retries}</dd>
        </div>
        <div>
          <dt>{t("gateway.upstreams.form.upstreamHost")}</dt>
          <dd>{cluster.upstreamHost ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("gateway.upstreams.table.routes")}</dt>
          <dd className="tnum">{cluster.routeCount}</dd>
        </div>
        <div>
          <dt>{t("gateway.upstreams.health")}</dt>
          <dd>
            <StatusMark status={cluster.healthCheckEnabled ? "active" : "disabled"} />
          </dd>
        </div>
        <div>
          <dt>{t("gateway.upstreams.form.healthPath")}</dt>
          <dd className="tnum">{cluster.healthCheckPath}</dd>
        </div>
      </dl>

      {canWrite ? (
        <div className="leaf-actions">
          <button type="button" className="btn btn-small" onClick={onEdit}>
            {t("common.edit")}
          </button>
          <AdvancedPatchButton
            deploymentId={cluster.deploymentId}
            kind="upstream"
            resourceId={cluster.id}
          />
          <button type="button" className="btn btn-small btn-quiet" onClick={onDelete}>
            {t("common.delete")}
          </button>
        </div>
      ) : null}

      <h3>{t("gateway.upstreams.destinations.title")}</h3>

      <div className="dest-list">
        {cluster.destinations.length === 0 ? (
          <p className="hint">{t("gateway.upstreams.destinations.empty")}</p>
        ) : (
          cluster.destinations.map((destination) => (
            <div className="dest-row" key={destination.id}>
              <span className="tnum">
                {destination.host}:{destination.port}
              </span>
              <span className="tnum muted">
                {t("gateway.upstreams.destinations.weight")} {destination.weight}
              </span>
              <StatusMark status={destination.enabled ? "active" : "disabled"} />
              {canWrite ? (
                <span className="dest-actions">
                  <button
                    type="button"
                    className="btn btn-small btn-quiet"
                    onClick={() => onEditDestination(destination)}
                  >
                    {t("common.edit")}
                  </button>
                  <button
                    type="button"
                    className="btn btn-small btn-quiet"
                    onClick={() => onDeleteDestination(destination)}
                  >
                    {t("common.delete")}
                  </button>
                </span>
              ) : null}
            </div>
          ))
        )}
      </div>

      {canWrite ? (
        <div className="leaf-actions">
          <button type="button" className="btn btn-small" onClick={onAddDestination}>
            {t("gateway.upstreams.destinations.add")}
          </button>
        </div>
      ) : null}
    </DetailLeaf>
  );
}
